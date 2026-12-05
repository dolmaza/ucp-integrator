# com.ucpintegration vendor extensions

Schemas of the gateway's own UCP extensions. They must be served at the URLs in their `$id`
(`https://ucpintegration.com/ucp/2026-08-25/schemas/shopping/…`): the business profile advertises them, and
agents bind the `com.ucpintegration` namespace to the `ucpintegration.com` authority.

| Capability | Extends | Adds |
| --- | --- | --- |
| `com.ucpintegration.shopping.buyer_identity` | `dev.ucp.shopping.checkout` | `buyer.personal_id`, `buyer.passport_no` |
| `com.ucpintegration.shopping.address_details` | `dev.ucp.shopping.checkout` | `district`, `landmark` on shipping destinations |
