# ADR-0008: Identity linking via integrator-hosted OAuth server + SMS OTP
Status: Accepted (Q24)

## Context
Georgian shops identify shoppers by phone number and rarely run an OAuth server.

## Decision
The integrator hosts the OAuth 2.0 authorization server for UCP identity linking (Authorization Code + PKCE). Shoppers sign in with an SMS one-time code (`ISmsSender`; first adapter: **Brevo** transactional SMS, chosen 2026-12-04; the port keeps the provider swappable), and the integrator links them to the platform customer through `ICustomerPort.FindByPhone`. It is off by default for each deployment; guest checkout always works.

## Amendment (6 December 2026): the phone alone does not prove the account

Security review finding H2. The decision above treats the phone on a store account as proof of who owns it. It is not: WooCommerce never verifies `billing_phone`, which is whatever was typed at a checkout or in the account page, and the plugin also matched `shipping_phone`, which is the recipient's number. Anyone who could receive a text on a number found on someone else's account could link an agent to that account, with its addresses and saved cards.

What changed:

- **Billing phone only.** The WooCommerce plugin's `GET /customers?phone=` matches `billing_phone` and no longer `shipping_phone`.
- **A first link is confirmed by email.** When the proven phone names a customer who has no active link with this agent, the gateway emails a one-time code to the address on that store account, and the shopper enters it before the consent step. The code follows the SMS code's policy (length, lifetime, attempts, cooldown, five sends a sign-in) and is keyed apart from it. The page shows the address masked (`n•••@example.ge`). Linking again with an agent the customer already has an active link with needs the phone only.
- **No email, no link.** An account with no usable email address cannot be linked; the page says to add one at the store.
- **The owner is told.** Every new link sends a notice to the account's address, naming the agent, so a link the owner did not make does not go unnoticed. It is best effort: the link stands if the notice does not leave.
- **Email channel.** `IEmailSender`, first adapter Brevo transactional email (`POST /v3/smtp/email`) with the same `brevo-api-key`. The settings gain an **email sender** address, which must be verified as a sender in Brevo. Linking is offered only when it is set: a deployment that had linking on is switched to "not offered" by this change until an admin sets it.

What this does not do: the store account's email is only as good as the platform's own handling of it. WooCommerce does not verify an address at registration either, but the address is the one the account's password reset goes to, so whoever controls it already controls the account.

