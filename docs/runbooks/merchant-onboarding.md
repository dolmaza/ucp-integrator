# Merchant onboarding: from a fresh install to the first agent order

For the store's integration engineer and its operations staff, once the gateway runs
([deploy runbook](deploy-vps.md), or [merchants on demand](on-demand-merchants.md) when the scripts built it). Every step happens in the admin console on the admin host. The **Overview** page
shows the same path under "Path to the first agent checkout", with a link to the area for each step.

| # | Step | Where | Who |
|---|---|---|---|
| 1 | Sign in and replace the first password | sign-in page | Admin |
| 2 | Connect the store platform | Connector | Integrator |
| 3 | Map and test every operation | Connector › Operations | Integrator |
| 4 | Publish the connector | Connector | Integrator |
| 5 | Store profile and buyer fields | Settings | Admin / Integrator |
| 6 | Shipping options (if the platform does not price them) | Fulfillment | Admin / Integrator |
| 7 | Ways to pay | Payments | Admin |
| 8 | Entry rules, then approve agents | Security, Agents | Admin / Integrator |
| 9 | Watch the first orders | Monitoring, Audit | anyone |

## 1. Sign in

Open `https://<ADMIN_DOMAIN>` and sign in with the bootstrap Admin from `deploy/vps/secrets/`
(`bootstrap-admin-email` and `bootstrap-admin-password`). The console asks for a new password straight away; the
password file is inert from then on ([runbook](deploy-vps.md#2-first-install)).

The console has three roles: **Admin** (everything, including payments, signing keys, identity linking and revealing
personal data in the audit), **Integrator** (the connector, agents and store settings) and **Viewer** (reads
everything, changes nothing). This release creates only the bootstrap Admin; there is no screen for adding staff
accounts yet, so share access deliberately.

Five wrong passwords lock an account for 15 minutes.

## 2. Connect the store platform

**Connector › Set up the connector.** Name it ("Main shop") and choose what to start from:

- **WooCommerce (Store API + companion plugin)**: install the UCP Integrator Connector plugin on the shop first
  ([plugin README](../../backend/ucp-integrator-woocommerce-plugin/README.md); details in
  [MAPPING.md › WooCommerce](../connectors/MAPPING.md#woocommerce)).
- **Mock shop (Generic REST)**: the reference platform; also the best worked example for a REST API of your own.
- **An empty definition**: for a platform no template covers ([MAPPING.md](../connectors/MAPPING.md)).

**Create the first draft**, then on the **Connection** tab:

1. **Base URL**: the platform's API root (WooCommerce: `https://<shop>/wp-json`). Point a draft at a staging store
   when one exists: tests create real carts and orders.
2. **Credentials**: store every secret the definition references (API keys, the WooCommerce plugin's shared secret as
   `woocommerce-connector-secret`). They are encrypted and never shown again; the header lists any still missing.
   An **Admin** then lists the **allowed hosts** of each secret the connector uses (the shop's host, and the token
   URL's host if it differs). A secret with no allowed host is sent nowhere, and tests fail with `Auth.SecretNotBound`
   until it has one. An Integrator can store and replace values but cannot set the hosts.
3. **Other allowed addresses**: anything else the connector calls, such as a token URL. Requests to any other address
   are refused.
4. **Payment paths**: only the ways of paying the platform can really carry (step 7 decides which are offered).

**Save changes.**

## 3. Map and test

**Operations** lists every canonical operation (`catalog.search`, `cart.create`, … `order.get`). A template has them
mapped; for your own platform write each one's request, response mapping and error rules ([MAPPING.md › The
definition](../connectors/MAPPING.md#the-definition)).

- **Test this operation** runs one operation against the store with the test input shown and returns the canonical
  output and the HTTP exchange (secrets masked). Use it while mapping.
- **Test all operations** runs the whole contract in order, each step feeding the next, and creates and then cancels a
  real test order. Only a passing full test marks the version **Tested**. **Problems** lists what fails validation.

A later edit makes the draft a plain draft again: test once more before publishing.

## 4. Publish

**Publish** a tested version: agents use it from their next request, and the gateway's UCP profile
(`https://<UCP_DOMAIN>/.well-known/ucp`) starts advertising its capabilities. The dialog shows what changed since the
live version.

To change a published connector, **Start a draft from vN**, edit, test, publish. If a new version misbehaves,
**Make vN live again** on an earlier one; published versions never change.

## 5. Store settings

**Settings › Store profile**: **Store name**, **Currency** (ISO code, such as GEL), **Storefront address** (where
agents send a buyer who cannot finish through the agent), **Terms of sale** and **Privacy policy** links, attached to
every checkout. **What buyers must give**: the fields an order needs (phone, address parts, personal ID…). Agents ask
the buyer for exactly these, so require only what the platform and couriers need.

If the platform does not price shipping itself, add the options on **Fulfillment**: title shown to buyers, price,
free-from amount, delivery estimate and the areas served (or a pickup address).

## 6. Ways to pay

**Payments › Ways to pay** (Admin). Offer only what the connector's payment paths carry:

| Path | What happens | Turn on when |
|---|---|---|
| **Store's payment page** | the agent hands the buyer a link; the buyer pays on the store's own checkout | always: works with any agent |
| **Cash on delivery** | the order is placed at once, paid to the courier | the store delivers with cash collection |
| **Wallet** | the buyer approves in a wallet; the platform charges a one-time token | the platform's gateway accepts external wallet tokens (describe the handler) |
| **Saved card, without the buyer** | an agent charges a saved card under a mandate the buyer signed | only deliberately: see below |

Under each path that is on, **Only with the buyer's signed approval** makes orders paid that way complete only with an
AP2 mandate. Leave it off unless every agent the store serves uses AP2: an agent without it cannot pay that way. A
saved card always needs the mandate.

Saved cards stay off until an Admin sets **Saved-card guardrails** (most for one order, most for one buyer in a day,
optional category list) and accepts the liability terms: the store is merchant of record and handles disputes. The
buyer must have linked their store account (Identity) and gets an SMS after every charge. The agent must present an
AP2 mandate the buyer approved in advance that names this store and the items, and that expires within 31 days; the
gateway refuses a saved-card charge under anything looser. What the store relies on when it turns this on is set out
in ADR-0013 (trust model).

Identity linking (**Identity**) needs, before it can be switched on: the Brevo API key, an SMS sender, and an **email
sender**, an address verified as a sender in Brevo. A shopper proves their phone with a texted code; the first time
they link an agent they also confirm a code emailed to the address on their store account, and that address is told
of every new link. A store account with no email address cannot be linked.

Sign-in codes are texted to Georgian numbers only, and at most 200 an hour in all, unless an Admin changes
**What texts may cost** under Identity. The overview warns when an hour's texts near that limit.

## 7. Let agents in

**Security › Entry rules** (Admin), from the next request on:

- **Request signatures**: keep **Signed requests only** in production. "Also accept unsigned requests" lets anyone
  claim to be an agent; use it only while testing.
- **An agent seen for the first time**: **Waits for approval** (recommended) holds it until someone approves it;
  "Is allowed at once" for an open storefront; "Is denied" when only agents you register get in.
- **Default rate limit** per agent, and how long finished sessions are kept.

Then on **Agents**:

- **Waiting at the gate** lists agents that called and are held. Check the name and profile address (the platform
  it claims to be, and whether it **signed its requests**), then **Approve** or **Deny**. Its next request goes
  through, or is refused, at once.
- **Register an agent** in advance with its profile URL (the `UCP-Agent` header it sends): it is allowed at once.
- An agent's **Record** sets its own rate limit and issues **API keys** for agent platforms that cannot sign; a key is
  shown once.

Give agent platforms the gateway's address, `https://<UCP_DOMAIN>`: they discover everything else from
`/.well-known/ucp` (REST and MCP at `/ucp/mcp`).

## 8. Check the first orders

- **Overview**: the gateway, the platform and the live connector at a glance, plus **Needs attention** (upstream
  errors, refused mandates, dead letters).
- **Monitoring**: agent calls, checkouts and how far they got, each operation's latency, the store platform's own
  answers, and order event **Deliveries** to agents. **Dead letters** are events whose retries ran out: fix the agent's
  endpoint, then replay them.
- **Audit**: every agent call with its payloads, personal data masked. **Reveal** (Admin only) is recorded before it
  shows anything.

## When something goes wrong

| Symptom | Look at |
|---|---|
| Agents get `profile_unreachable` | the agent's profile URL must be public https; the gateway never fetches private addresses |
| An agent is refused | Agents: is it waiting, denied, or over its rate limit? Security: signatures required? |
| Checkouts fail at the platform | Monitoring › Store platform: which operation errors; re-run it under Connector › Operations |
| `mandate_scope_mismatch` on completion | the cart or price changed after the buyer approved; the agent must ask again |
| Order updates never reach an agent | Monitoring › Deliveries and Dead letters |

Operator tasks (deploy, roll back, backups, secret rotation) are in the [VPS runbook](deploy-vps.md).
