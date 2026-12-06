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
   Answer:
2. Does the venue network allow the `cloudflared` tunnel, and do Flitt's callbacks arrive through it?
   Answer:
3. Does Flitt accept the first real `checkout/url` request (our signature)?
   Answer:
4. Is `verification=Y` accepted for the card save?
   Answer:
5. Does the test merchant give a `rectoken` (which card, what `rectoken_lifetime`)?
   Answer:
6. Does `/api/recurring` charge the saved card, and how long does it take?
   Answer:
7. Does the live example on Flitt's signature page reproduce with our code (`P sign`)?
   Answer:
8. Does the saved real callback's signature verify with T04's code (the receiver prints it)? How
   are nested objects in a callback signed?
   Answer:
9. Is a callback sent for a recurring charge? For a reversal?
   Answer:
10. Are the answers of `recurring`, `status` and `reverse` signed, and is the `checkout/url`
    answer unsigned? Are answers wrapped in `{"response": ...}`? (`signature_verifies` in each
    response fixture.)
    Answer:
11. What does a status read of an order id that was never sent answer (code, message)? Does
    T04's "order not found" pattern match it?
    Answer:
12. What does a second request with an already used order id answer (1013 expected)?
    Answer:
13. What does a second reversal with an already used `reverse_id` answer, and does the order's
    `reversal_amount` change?
    Answer:
14. Which `reverse_status` values appear, and does decision D3 row 48 hold?
    Answer:
15. Do `reversal_amount` and `actual_amount` in a status read show the full and the partial
    refund as expected; does `order_status` become `reversed`?
    Answer:
16. Do the outputs (terminal, fixtures, this file) follow the no-secrets rule?
    Answer:
17. Decision: `FLITT_CARD_MODE`, `FLITT_CHARGE_MODE`, `FLITT_REFUND_MODE` (each `real` or
    `simulated`), with the reason.
    Answer:

## Results

Written by the script after every run; do not edit between the markers.

<!-- flitt-proof-results:start -->
<!-- flitt-proof-results:end -->
