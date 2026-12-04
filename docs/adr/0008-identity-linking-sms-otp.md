# ADR-0008: Identity linking via integrator-hosted OAuth server + SMS OTP
Status: Accepted (Q24)

## Context
Georgian shops identify shoppers by phone number and rarely run an OAuth server.

## Decision
The integrator hosts the OAuth 2.0 authorization server for UCP identity linking (Authorization Code + PKCE). Shoppers sign in with an SMS one-time code (`ISmsSender`; first adapter: **Brevo** transactional SMS, chosen 2026-12-04; the port keeps the provider swappable), and the integrator links them to the platform customer through `ICustomerPort.FindByPhone`. It is off by default for each deployment; guest checkout always works.
