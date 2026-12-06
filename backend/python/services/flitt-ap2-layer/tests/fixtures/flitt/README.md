# Flitt fixtures (written by the T05 sandbox proof)

`scripts/flitt_proof.py` writes these files during a live run against Flitt's **public test
merchant** 1549901 (secret `test`, both published by Flitt). No file here comes from a real
card or a real merchant.

Per call, two files named after the step label:

| Label | Call |
|---|---|
| `save` | `POST /api/checkout/url`, card-save order (`required_rectoken=Y`, `verification=Y`) |
| `wait` | `POST /api/status/order_id` of the save order; the last poll, when it was final |
| `charge` | `POST /api/recurring` with the saved card |
| `status-after-charge` | status of that charge |
| `refund` | `POST /api/reverse/order_id`, full reversal of `charge` |
| `status-after-refund` | status after the full reversal |
| `charge-2` | a second `/api/recurring` charge |
| `partial-refund` | partial reversal of `charge-2` |
| `status-after-partial-refund` | status after the partial reversal |
| `unknown-order` | status of an order id that was never sent |
| `duplicate-order` | `/api/recurring` again with the order id of `charge` |
| `duplicate-reverse` | the partial reversal again with the same `reverse_id` |
| `status-after-duplicate-reverse` | status after that repeat |

- `<label>.request.json`: method, URL and the JSON body as sent. `signature` is as on the wire.
- `<label>.response.json`: HTTP status, duration in ms, `signature_verifies` (our recipe checked
  against Flitt's signature on the raw answer, before masking; `null` when unsigned) and the
  body. In both files `rectoken` and any card number are masked to their last 4 characters, so
  a masked answer that carried a `rectoken` no longer verifies; use `signature_verifies`.

Callbacks, written by the `callbacks` receiver:

- `callback-<nnn>-server.json`: a body Flitt POSTed to `server_callback_url` (`/flitt/callback`).
- `callback-<nnn>-return.json` or `.txt`: the browser's POST to `response_url` (`/card/return`);
  `.txt` when it was form-encoded.

Callback files are kept **byte for byte, `rectoken` included**, because the signature test needs
the exact bytes. That `rectoken` is a value of the public test merchant (spec Q9); it charges
nothing real and anyone with the public test secret can see the same orders.
