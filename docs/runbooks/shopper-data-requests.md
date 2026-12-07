# A shopper asks for their data, or to have it erased

The gateway holds little about a shopper, and only for shoppers who linked their store account to an assistant: the
link itself (phone, name, email, sealed), their sign-ins, the checkouts and orders made through the link, the order
snapshot and order webhooks of each, and the audit entries of the calls about them.

Both requests are made by an Admin over the API (there is no console page), and both are written to the admin action
log with the phone masked. Find the shopper by the **phone** they linked with, by their **customer reference** at the
store, or both.

```bash
# Access request: everything held, with personal data unmasked. Treat the answer as personal data.
curl -X POST https://$ADMIN_DOMAIN/admin/shopper-data/export \
  -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
  -d '{"phone": "+995555123456"}'

# Erasure request. It cannot be undone.
curl -X POST https://$ADMIN_DOMAIN/admin/shopper-data/erase \
  -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
  -d '{"customerRef": "501"}'
```

`404` means nothing is held for that shopper.

## What an erasure does

| Held | After |
|---|---|
| Identity links, and their access and refresh tokens | deleted; the assistant can no longer act for the shopper |
| Sign-ins in progress and the per-phone send history | deleted |
| Order snapshots and order webhook payloads | deleted |
| Audit entries of calls about their checkouts and orders | kept, with their masked payloads; the sealed (revealable) payloads are removed |
| Checkouts and orders | kept without the link or the customer reference: they are the store's record of a sale and name no person |

The answer counts each of these.

## What it does not do

- **Charges from the last 24 hours keep the customer reference** (`chargesKeptForTheDailyLimit` in the answer), so
  the daily saved-card limit still holds. Run the erasure again a day later to clear them.
- **Checkouts made without a linked identity** name no shopper outside their sealed snapshot, so they cannot be found
  by phone or customer reference. They are removed by the retention purge (Security → Policy → data retention).
- **The store's own platform** (WooCommerce, the shop's database) holds the customer account, addresses and orders.
  Erase those there.
- **Backups** taken before the erasure still hold the data until they age out.
- **The admin action log** keeps the record that the request was handled: who, when, and the masked phone or the
  customer reference.
