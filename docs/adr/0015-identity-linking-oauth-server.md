# ADR-0015: The identity linking authorization server, its clients, tokens and SMS sign-in
Status: Accepted (Phase 7). Builds on ADR-0007, ADR-0008, ADR-0012 and ADR-0013; amends ADR-0012's retention purge.

## Context
ADR-0008 chose to host the OAuth 2.0 authorization server for UCP identity linking (`dev.ucp.common.identity_linking`, `2026-08-25`) and to sign shoppers in with an SMS code. The spec asks the business for RFC 8414 metadata with `S256` PKCE and `authorization_response_iss_parameter_supported: true`, exact redirect URI matching (any port on loopback), RFC 7009 revocation in which revoking a refresh token ends the access tokens issued from it, tokens sent as `Authorization: Bearer`, and a 401 with `WWW-Authenticate` and `identity_required` for a token it will not honour. It leaves client registration to the business.

## Decision
**Clients are registered by an Admin, one per agent.**
- An Admin registers each OAuth client in the console and binds it to one approved agent. A token is honoured only on a request from that agent, after it has been admitted (ADR-0012), so a leaked token cannot be replayed by another agent.
- A client is public (`none`, PKCE only) or confidential (`client_secret_basic` or `client_secret_post`, plus PKCE). Secrets (`ucpcs_`) are shown once and stored as SHA-256.
- Redirect URIs: https, http on `127.0.0.1`/`[::1]` (any port), or an app scheme containing a dot; no fragments; at most ten. Matching is exact otherwise.
- No dynamic registration (RFC 7591). It can be added later without changing tokens.

**Endpoints.** `/.well-known/oauth-authorization-server` (RFC 8414) and `/.well-known/oauth-protected-resource` (RFC 9728), `GET /oauth/authorize`, the hosted pages under `/oauth/login/{id}`, `POST /oauth/token` and `POST /oauth/revoke`. The issuer is `Ucp:PublicBaseUrl`. The metadata answers 404, and the profile omits the capability, unless linking is **active**: switched on, a sender set, the Brevo key in the vault, and the published connector maps `customer.findByPhone`.

**One scope.** `dev.ucp.shopping.checkout:manage`. The profile's capability config declares `scopes: {}`: no operation requires a linked buyer, so guest checkout always works (ADR-0008).

**Tokens are opaque.** Access (`ucpat_`), refresh (`ucprt_`) and authorization codes (`ucpac_`) are random 256-bit values stored as SHA-256.
- The code lives 60 s and works once. A second exchange means it leaked: the link and everything issued from it are revoked (RFC 6749 §4.1.2).
- Refresh tokens rotate. Presenting a used one revokes the link (reuse detection). A refresh may narrow the scope, never widen it.
- Revoking a refresh token revokes the access tokens of its link; revoking an access token revokes only it. Revocation answers 200 whatever the token.
- Lifetimes are settings: access 5 min to 24 h (default 60 min), refresh 1 to 365 days (default 90).
- Linking the same customer through the same client again replaces the link's tokens rather than adding a second link.
- An Idempotency-Key is scoped to the linked buyer as well as the agent, so a key reused under another buyer's token never replays the first buyer's checkout.

**Sign-in.** The hosted pages are plain server-rendered HTML in English and Georgian, styled in the console's Checkpoint world and led by the store's name.
- A sign-in is bound to the browser that started it: a random `HttpOnly`, `SameSite=Lax` cookie scoped to `/oauth`, whose hash is stored on the request. A form posted from elsewhere finds no sign-in, which is also the CSRF defence. The page's CSP allows form posts only to itself and the client's redirect origin.
- Phone numbers are normalised to E.164 (a bare Georgian mobile number gets +995).
- The code (4 to 8 digits, default 6) is an HMAC keyed from the vault master key, valid 60 to 900 s, with 3 to 10 wrong tries before the sign-in fails. A new code waits for a cooldown. A sign-in sends at most five codes, and a phone gets at most 1 to 20 codes an hour across sign-ins (wrong codes count too).
- **A guess is answered only once its outcome is saved** (security review finding H1). Saving is checked against the sign-in's revision, so of several guesses sent at once one is counted and answered at a time. A guess that lost the race is judged again against the sign-in as it then stands, up to three times, and after that is told only to try again, with nothing about its code. Before this, parallel wrong codes all read the same failure count, each was told "wrong", and one failure was saved: the attempt limit did not hold. Wrong codes are also capped per phone: once a phone has had the maximum number of wrong codes within an hour, over all its sign-ins, no sign-in for it verifies a code until the hour has passed. That check and the count are not one atomic step across sign-ins, so sign-ins guessing at once can overshoot it by at most one guess each. The per-IP limit on the OAuth and sign-in endpoints counts an IPv6 /64 as one client.
- A code is recorded before it is texted. Saving it is checked against the sign-in's revision, so racing sends on one sign-in cannot both pass the cooldown or the cap; the phone's send is recorded before its hourly cap is counted again, so racing sign-ins cannot pass it together either. A code that is refused at that point, or that Brevo does not accept, is withdrawn and the shopper may try again at once; the send still counts.
- After the phone is proven the connector looks the customer up. No account: the shopper may try another number. The consent page names the agent and what it may do. Deny returns `access_denied`; every response carries `state` and `iss` (RFC 9207). Until the client and redirect URI are known good, errors are shown on a page and never redirected.

**SMS.** `ISmsSender` with a Brevo transactional SMS adapter (`POST /v3/transactionalSMS/sms`). The API key is the vault secret `brevo-api-key`, read on each send. Georgian text is sent as Unicode. In Development `Sms:Provider=Log` writes texts to the log instead.

**What texts may cost** (security review finding M5). Anyone can open a sign-in and ask for a code, and every text is paid for. Four limits hold whatever numbers are tried:

- **Countries.** A code is texted only to numbers whose country calling code is on the settings' list, `995` by default. Texts abroad cost the most and are what SMS pumping aims at.
- **An hourly total.** At most `MaxSmsPerHour` sign-in codes are texted in an hour over all phones (default 200, 10 to 10000). At the limit no code is sent until the hour clears, so it also stops real shoppers: the overview warns at 80% (`sms_budget`) and turns critical at the limit.
- **Per network.** One IP, or one IPv6 /64, may ask for 30 codes an hour by text or email (`RateLimiting:Auth:CodeSendPermitLimit`), over all its sign-ins. A mobile carrier puts many shoppers behind one address, so it is not a per-person limit.
- **Per phone and per sign-in**, as before: five codes a phone an hour, five a sign-in, with the cooldown.

The text names the agent ("123456 is your code to link Shopping Assistant to your account"), cut to 30 characters, so a shopper talked into reading out a code can see what it would be used for. No CAPTCHA or other interactive challenge was added: it would need a third-party service on a page that today loads nothing from outside, and the limits above bound the cost without one. Revisit if the hourly total is ever reached by abuse.

**Email confirmation of a first link** (ADR-0008, amendment). Between the texted code and consent, a sign-in that would create a new link waits in `AwaitingEmailCode` for the code emailed to the store account's address (`POST /oauth/login/{id}/email-code`, `/email-resend`). `IEmailSender` has a Brevo transactional email adapter (`POST /v3/smtp/email`) that uses the SMS adapter's key and base URL; with `Sms:Provider=Log` in Development emails are written to the log as texts are. After the token exchange creates a link, the account's address gets a notice naming the agent.

**What a link gives the agent.** The bearer's buyer is prefilled from the store profile captured at linking; the shopper's saved addresses are offered as shipping destinations `saved_<digest>`, an id derived from the address itself so it survives reordering and stops matching once the address is changed or removed, and chosen with `selected_destination_id`; saved cards work through payment path d (ADR-0013), with an SMS to the linked phone after each charge when enabled.

**Privacy.** The phone and the profile are sealed with the PII protector (ADR-0007); lookups use an HMAC of the phone. The console shows phones masked (`+995 ••• ••• •56`). The retention purge removes sign-ins a day after they expire, phone throttle events after a day, tokens a day after they expire or are revoked, and revoked links after the retention period.

## Consequences
- Agents onboard through the store's Admin, as for API keys (ADR-0012).
- A disabled client or switched-off linking stops every token at once, without deleting links.
- The OTP sender ID must be registered with Brevo for Georgian carriers before go-live; this is operational, not code.

## Amendment (6 December 2026): token edge cases (security review L2)

- **Who is asking is settled before the replay rule.** At the token endpoint the redirect URI and the PKCE verifier are checked before a spent authorization code is treated as replayed. Only the party that knows the verifier can trigger the revocation RFC 6749 §4.1.2 asks for. Before, anyone who saw a spent code (in a log or a browser history) could end the shopper's link with it.
- **A refresh sent again right away is a retry.** For `Ucp:RefreshRetryGrace` (30 seconds) after a refresh token is exchanged, sending it again returns the same new tokens and issues nothing. The answer to the first exchange is kept for that time on the consumed token's row, sealed with the vault key, and cleared at the link's next refresh. After the grace period a second use is still theft: the link and all its tokens are revoked. Someone who steals a refresh token and replays it inside the 30 seconds gets the same tokens the platform got; the next rotation then has two holders of one token, and the second to use it is caught by the rule above. While the first exchange is still being answered a duplicate gets `invalid_grant` and revokes nothing.
- **Revoking a link's tokens commits with the link.** `RevokeLinkTokensAsync` runs in a transaction that `UnitOfWork.SaveChangesAsync` commits with the tracked changes: the link's new state and, on linking again, the new tokens. Before, the old tokens were revoked on a connection of their own, so a failed save left a link with no tokens at all. RFC 7009 revocation by the platform still takes effect at once.

