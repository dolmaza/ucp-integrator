# ADR-0014: Orders, the outbox, the Worker and order webhooks
Status: Accepted (Phase 6). Builds on ADR-0003, ADR-0007, ADR-0012 and ADR-0013; amends ADR-0012's retention purge.

## Context
A completed checkout hands the order to the platform (ADR-0003), but UCP `2026-08-25` asks the business to keep the agent informed afterwards: `GET /orders/{id}` returns the full order entity, and every change is pushed to the agent's `webhook_url` as a signed Order Event Webhook that is retried until acknowledged (order.md). The gateway therefore needs background work, a message bus and a way to learn of order changes on the platform. ARCHITECTURE §0.1 adds the Worker, RabbitMQ and the outbox together, when the first background work appears.

## Decision
**Orders are followed, not owned.**
- An `Order` aggregate is created in the same transaction as the checkout's completion. A domain-event subscriber reacts to `CheckoutCompleted` before the unit of work commits, so `GET /orders/{id}` works the moment `/complete` answers.
- The agent-facing order id stays the platform's order reference: it is the checkout's `order.id`.
- The order keeps only what it needs: who placed it, from which checkout, the state last seen on the platform, the shipment, and when each milestone was first seen. Lines, totals and the chosen fulfilment come from the sealed checkout snapshot (ADR-0007).
- Every change bumps a revision and raises `OrderUpdated`. The platform is the source of truth, so a reported state is taken as is, even one that seems to step back.
- A reference that now names another checkout's order means the platform handed it out again (a rebuilt store, or a connector moved to another store). The stale order is replaced, together with its webhook history.

**Learning of changes.** Platform webhooks and polling are signals only: each names an order, and the gateway reads it back with `order.get` (ADR-0003).
- `POST /platform/webhooks/orders` is anonymous and authenticated by HMAC-SHA256 over the raw body.
  - The header, its prefix, the encoding (hex or base64) and the JSONPath to the order reference are configuration (`PlatformWebhooks`).
  - The secret lives in the vault (`platform-webhook-secret`). A configured development secret is honoured in Development only.
  - The endpoint answers 404 until it is enabled.
- The Worker polls `orderEvents.pollChangedSince` every 30 s with a cursor per connector version. The cursor moves only after every change in the page was synced.
- The Worker cancels orders still unpaid an hour after they were placed, on the platform first, releasing their stock (PLAN §3.3, step 7). The order is read first. One the platform reports paid, or on hold for later payment as cash on delivery is, completes the checkout; one it reports canceled or failed ends it. Either way the checkout leaves the sweep.
- `POST /platform/webhooks/orders` reads at most 256 KiB plus one byte before refusing, whether or not the request declares its length.

**Transactional outbox and RabbitMQ.**
- Integration messages (`order.changed`, `platform.order_signal`) are written to `outbox_messages` in the transaction that caused them.
- The Worker's relay publishes them oldest first with publisher confirms, taking rows `for update skip locked` so several Workers share the outbox. Delivery is at least once.
- One topic exchange and one work queue. A failed message goes to a `.retry` queue (TTL, then dead-lettered back to the exchange). After 30 attempts, or when the message is unreadable, it goes to a `.parked` queue for a person. No message blocks the queue.
- `RabbitMQ.Client` 7.x is used directly, not MassTransit. The topology is small, and the outbox already provides the guarantees MassTransit would add.

**Order webhooks to agents.**
- One `WebhookDelivery` per order revision: `(order_id, order_revision)` is unique, so a redelivered message never sends an event twice.
- The body is the full order entity. `Webhook-Id` (the delivery id) and `Webhook-Timestamp` (the event time in whole seconds) and the body stay the same across retries. The body is stored sealed (ADR-0007).
- Each attempt is signed with the business key published at `/.well-known/ucp` (ADR-0012). The RFC 9421 `sig1` covers `@method @authority @path content-digest content-type ucp-agent webhook-id webhook-timestamp`. `UCP-Agent` names the business profile. A delivery is never sent unsigned.
- The target is the agent profile's `dev.ucp.shopping.order` `config.webhook_url`. It is fetched with the same SSRF guard as profiles: https only, public addresses only, no redirects, a 10 s timeout. `Ucp:AllowInsecureProfileUrls` relaxes the guard for development and conformance.
- The consumer that creates a delivery attempts it at once, holding a 30 s lease. Retries are picked up by a 1 s sweep that claims due rows with `skip locked`. The backoff is 1 s, 5 s, 30 s, 2 min, 10 min, 30 min, 1 h, 3 h, 6 h and 12 h, about 22 h in all. After the last retry the delivery is dead-lettered.
- The console lists deliveries by status. Admins and integrators replay a dead letter as the same event with a fresh round of retries.

**The Worker host.** `UcpIntegrator.Worker` shares Domain, Application and Infrastructure with the API and serves only `/alive` and `/health`. It runs:
- the outbox relay and the consumer;
- the webhook retry sweep;
- order polling;
- the pending-order sweep;
- the retention purge, moved from the API.

The API alone migrates the database and bootstraps the signing key; the Worker starts after it.

**Retention (amends ADR-0012).** The purge runs in the Worker. Besides test runs and ended sessions, it deletes orders untouched past the retention period, finished webhook deliveries with their sealed bodies, and outbox rows published more than a week ago.

**Routes nothing serves.** Unknown paths answer 404, and known paths called with the wrong method answer 405, before authorization runs. The fallback policy would otherwise answer 401, which tells an agent the wrong thing: UCP defines no `PUT /orders/{id}`, and agents read 404 and 405 as "not offered".

## Consequences
- The order and webhook conformance tests pass, including retry with a stable identity. `PUT /orders/{id}` and the `/testing/simulate-shipping` hook are not offered, so the suite skips the tests that need them; shipping updates are covered by the API's end-to-end tests through the mock shop.
- Running the gateway now takes RabbitMQ and the Worker. An API without a Worker still answers orders, because `GET /orders` syncs from the platform, but sends no webhooks.
- The outbox is the place for future integration events (audit, metrics, notifications) without another bus.
