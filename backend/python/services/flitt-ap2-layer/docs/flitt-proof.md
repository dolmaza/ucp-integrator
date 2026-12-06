# Flitt sandbox proof (T05)

## What this is

A run of the real Flitt API with Flitt's public test merchant (1549901, secret `test`, both
published by Flitt). A person saves a test card in the browser and passes 3-D Secure; the script
then charges the saved card, reads the status, refunds, and saves every request and answer as a
fixture in `tests/fixtures/flitt/`. It answers the questions below and decides the three modes
`FLITT_CARD_MODE`, `FLITT_CHARGE_MODE` and `FLITT_REFUND_MODE`.

The script is `scripts/flitt_proof.py`. It never prints the secret, a card number or the
saved-card token (only the token's last 4 characters). Its state, including the token, is in
`data/flitt-proof/state.json`, which git ignores.

## Commands, in order

Run everything from `backend/python`. `P` below stands for
`uv run python services/flitt-ap2-layer/scripts/flitt_proof.py`.

1. Terminal 1, the callback receiver (leave it running):
   `P callbacks --port 8765`
2. Terminal 2, the tunnel (leave it running):
   `cloudflared tunnel --url http://localhost:8765`
   Copy the `https://<name>.trycloudflare.com` address it prints.
3. Terminal 3, every step below:
   `export FLITT_CALLBACK_BASE_URL=https://<name>.trycloudflare.com`
4. `P save`: prints the checkout URL. Do the browser part below.
5. `P wait`: polls the save order every 3 s until it is final; keeps the saved-card token.
6. `P all`: charge, status, refund, status, partial-refund (second charge, partial reversal,
   status), unknown-order, duplicate-order, duplicate-reverse (and a status read after it).
   Each of these also runs on its own: `P charge`, `P status`, `P refund`, `P status`,
   `P partial-refund`, `P unknown-order`, `P duplicate-order`, `P duplicate-reverse`.
7. Signature page example: open https://docs.flitt.com/api/building-signature/, copy the
   example's parameters, run `P sign name=value ...` with them (quote values with spaces;
   `FLITT_SECRET_KEY` must be the secret the example uses), and compare with the page's value.

Without the tunnel (step 2 and 3 skipped) the proof still runs; no `server_callback_url` is sent
and status reads decide every outcome (decision D3 row 45).

## In the browser

1. Open the checkout URL that `save` printed.
2. Card number `4444 5555 6666 1111` (Visa, 3-D Secure, approves). Any future expiry date, any
   CVV2 (for example `12/30` and `123`), any name.
3. Pass the 3-D Secure page (approve or confirm the test challenge).
4. After payment the browser goes to `http://localhost:8765/card/return`. The receiver saves that
   POST; the page says to go back to the terminal.
5. If `wait` reports no saved-card token, run `P save` again and pay with `4444 5555 1111 6666`
   (Visa, no 3-D Secure, approves). If Flitt refuses `verification=Y`, write it below; the spec's
   fallback is a real 1.00 GEL save charge that is then reversed.

## Questions the proof answers

1. Does the venue network reach `pay.flitt.com`?
   Answer: Yes. Every call answered HTTP 200; status reads took 114 to 141 ms, charges 547 and 929 ms, reversals 167 to 375 ms.
2. Does the venue network allow the `cloudflared` tunnel, and do Flitt's callbacks arrive through it?
   Answer: No. `cloudflared tunnel --url` failed twice with `remote error: tls: handshake failure` on its request to `api.trycloudflare.com` (curl reaches that host). So no server callback was received in this run; status reads decided every outcome.
3. Does Flitt accept the first real `checkout/url` request (our signature)?
   Answer: Yes: `response_status=success` with a checkout URL (426 ms). The answer is not signed.
4. Is `verification=Y` accepted for the card save?
   Answer: Yes. The save order sent `verification=Y` and `required_rectoken=Y` and was approved for 1.00 GEL (`actual_amount=100`).
5. Does the test merchant give a `rectoken` (which card, what `rectoken_lifetime`)?
   Answer: Yes. Card 4444 5555 6666 1111 (3-D Secure passed by the owner) gave a `rectoken`; `rectoken_lifetime` is `01.01.2027 00:00:00`.
6. Does `/api/recurring` charge the saved card, and how long does it take?
   Answer: Yes. Two charges by token were approved: 929 ms and 547 ms. No 3-D Secure step.
7. Does the live example on Flitt's signature page reproduce with our code (`P sign`)?
   Answer: Not run in this session. Our signature is accepted by Flitt on every request, and Flitt's own signatures on the reverse answers and on the browser return verify with our code, which is stronger evidence than the documented example.
8. Does the saved real callback's signature verify with T04's code (the receiver prints it)? How
   are nested objects in a callback signed?
   Answer: No server callback arrived (no tunnel). The form that Flitt made the browser post to `response_url` did arrive (`callback-001-return.txt`) and its signature verifies with T04's code; `tests/flitt/test_real_answers.py` checks it. How nested objects in a JSON callback are signed is still not measured.
9. Is a callback sent for a recurring charge? For a reversal?
   Answer: Not measured: no tunnel, so no callback address was sent.
10. Are the answers of `recurring`, `status` and `reverse` signed, and is the `checkout/url`
    answer unsigned? Are answers wrapped in `{"response": ...}`? (`signature_verifies` in each
    response fixture.)
    Answer: All answers are wrapped in `{"response": ...}`. `checkout/url` and failure answers are unsigned. Success answers of `recurring`, `status` and `reverse` are signed and verify (`signature_verifies: true`). The test merchant also returns `response_signature_string`, which repeats every value, the saved-card token included; the script now masks it.
11. What does a status read of an order id that was never sent answer (code, message)? Does
    T04's "order not found" pattern match it?
    Answer: `response_status=failure`, `error_code=1018`, `error_message=Order not found`, unsigned. T04's message pattern matched; the code now also matches on 1018.
12. What does a second request with an already used order id answer (1013 expected)?
    Answer: `response_status=failure`, `error_code=1013`, "Duplicate order `<id>` for merchant `1549901`". Nothing is charged again.
13. What does a second reversal with an already used `reverse_id` answer, and does the order's
    `reversal_amount` change?
    Answer: It answers success with `reverse_status=approved` and the same `reversal_amount` (100), and the order's `reversal_amount` stays 100. So a repeated reversal with the same `reverse_id` is idempotent.
14. Which `reverse_status` values appear, and does decision D3 row 48 hold?
    Answer: Only `approved` appeared (three reversals). D3 row 48 holds for that value; `declined`, `created` and `processing` were not seen.
15. Do `reversal_amount` and `actual_amount` in a status read show the full and the partial
    refund as expected; does `order_status` become `reversed`?
    Answer: Yes. After a full refund: `order_status=reversed`, `reversal_amount=100`, `actual_amount=100`. After a partial refund of 100 on 200: `order_status=approved`, `reversal_amount=100`, `actual_amount=200`. Note: a status read of a fully refunded order says `reversed`, which the charge mapping reads as `needs_review`; the refund path must read `reversal_amount`, not `order_status`.
16. Do the outputs (terminal, fixtures, this file) follow the no-secrets rule?
    Answer: After one fix, yes. The first `wait.response.json` held the token inside `response_signature_string`; the file was corrected and the script now masks a token first seen in the same answer (test added). `callback-001-return.txt` keeps the token on purpose, byte for byte, for the signature test; it belongs to a test card on the public test merchant.
17. Decision: `FLITT_CARD_MODE`, `FLITT_CHARGE_MODE`, `FLITT_REFUND_MODE` (each `real` or
    `simulated`), with the reason.
    Answer: `FLITT_CARD_MODE=real`, `FLITT_CHARGE_MODE=real`, `FLITT_REFUND_MODE=real` for the live demonstration: all three worked on the test merchant. The offline quickstart keeps all three `simulated`.

## Results

Written by the script after every run; do not edit between the markers.

<!-- flitt-proof-results:start -->
| Step | HTTP | Flitt status fields | Our reading | Duration (ms) | At (UTC) |
|---|---|---|---|---|---|
| save | 200 | response_status=success | created | 426 | 2026-12-06 07:22:54 |
| wait | 200 | response_status=success, order_status=approved, actual_amount=100, reversal_amount=0 | approved | 133 | 2026-12-06 07:25:26 |
| charge | 200 | response_status=success, order_status=approved, actual_amount=100, reversal_amount=0 | approved | 929 | 2026-12-06 07:25:34 |
| status-after-charge | 200 | response_status=success, order_status=approved, actual_amount=100, reversal_amount=0 | approved | 141 | 2026-12-06 07:25:34 |
| refund | 200 | response_status=success, reverse_status=approved, reversal_amount=100 | done | 372 | 2026-12-06 07:25:34 |
| status-after-refund | 200 | response_status=success, order_status=reversed, actual_amount=100, reversal_amount=100 | needs_review | 134 | 2026-12-06 07:25:35 |
| charge-2 | 200 | response_status=success, order_status=approved, actual_amount=200, reversal_amount=0 | approved | 547 | 2026-12-06 07:25:35 |
| partial-refund | 200 | response_status=success, reverse_status=approved, reversal_amount=100 | done | 375 | 2026-12-06 07:25:35 |
| status-after-partial-refund | 200 | response_status=success, order_status=approved, actual_amount=200, reversal_amount=100 | approved | 122 | 2026-12-06 07:25:36 |
| unknown-order | 200 | response_status=failure, error_code=1018, error_message=Order not found | not_found | 125 | 2026-12-06 07:25:36 |
| duplicate-order | 200 | response_status=failure, error_code=1013, error_message=Duplicate order `gaia26-pay-b08cfca471d44639848d2ea79d534940` for merchant `1549 | FlittRejected 1013 | 377 | 2026-12-06 07:25:36 |
| duplicate-reverse | 200 | response_status=success, reverse_status=approved, reversal_amount=100 | done | 167 | 2026-12-06 07:25:36 |
| status-after-duplicate-reverse | 200 | response_status=success, order_status=approved, actual_amount=200, reversal_amount=100 | approved | 121 | 2026-12-06 07:25:36 |
<!-- flitt-proof-results:end -->

## Live run through the layer (6 December 2026)

After the script proof above, the whole layer was run against Flitt's test merchant: the layer and the mock client in Docker, with `FLITT_CARD_MODE`, `FLITT_CHARGE_MODE` and `FLITT_REFUND_MODE` all `real`, and no tunnel (no server callbacks; status reads decide).

- **Card:** saved through the layer's own `/card` page. The page sent the browser to Flitt's test page, a person typed the test card and passed 3-D Secure, Flitt sent the browser back, and the page showed the card `444455XXXXXX1111` as saved and not simulated.
- **Scenarios:** all eight mock-client scenarios passed with exit status 0: `in-limit`, `refund`, `decline`, `over-budget-approval`, `two-shops`, `reused-token`, `replay`, `wrong-agent-key`.
- **Real charges:** 10 charges of 80.00 GEL by saved-card token, each approved by Flitt; the charge call took 566 to 1127 ms as seen by the shop (the layer's own steps took 1 to 19 ms).
- **Real refunds:** one payment refunded in two parts, 30.00 GEL (468 ms) and 50.00 GEL (457 ms); both refund records verify.
- **Decline:** the one declined charge is the demo switch (labelled simulated); Flitt was not called for it.
- **Ledger after the run:** 9 payments `charged` (720.00 GEL), 1 `refunded`, 2 refunds `done`; `spent` 720.00 GEL and `reserved` 0 across the limit sets, which matches. `/healthz` showed no Flitt error and the audit chain verified after every scenario.

Not covered by this run: a real decline by Flitt (a declined test card), a Flitt timeout, and server callbacks.

