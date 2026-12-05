# ADR-0009: WooCommerce companion plugin (PHP)
Status: Accepted (Q22, Q34)

## Context
The standard WooCommerce APIs lack four things: finding a customer by phone, paying with an external token or saved token, exposing payment-method capabilities, and order webhooks we can sign and control.

## Decision
Ship a thin PHP WordPress plugin ("UCP Integrator Connector") in `backend/ucp-integrator-woocommerce-plugin/`. It authenticates with the integrator over HMAC and delegates payment to the shop's installed payment plugins. It has its own CI (PHPUnit) and produces a zip artifact.

## Consequences
ADR-0017 records what the plugin ended up covering, and why no C# code adapter was needed beside it.

This adds PHP outside the `start-up-skills` stack, deliberately scoped as a thin layer. It lives under `backend/` because the repo root may only hold `backend/`, `frontend/`, `mobile/` and `docs/`.
