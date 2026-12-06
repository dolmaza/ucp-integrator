"""Live smoke test against the configured merchant (GATEWAY_MERCHANT_URL). Not part of CI.

Fetches the merchant's profile, then runs a signed search, product, checkout create, update to ready_for_complete
and cancel, verifying every response signature. The buyer below is a made-up test buyer.

    uv run --env-file .env python scripts/live_smoke.py [query]
"""

import asyncio
import sys

import httpx2

from gateway.checkout import create_body, shipping_group, update_body
from gateway.config import Settings
from gateway.merchant import MerchantClient, MerchantError
from gateway.signing import SigningKey

TEST_BUYER = {
    "first_name": "Test", "last_name": "Buyer", "phone_number": "+995500000000", "street_address": "Test street 1",
    "address_locality": "Tbilisi", "address_country": "GE", "postal_code": "0100",
}


async def main(query: str) -> int:
    settings = Settings.from_env()
    key = SigningKey.load_or_create(settings.signing_key_path)
    print(f"agent profile:  {settings.profile_url}\nagent kid:      {key.kid}")
    async with httpx2.AsyncClient(timeout=20) as http:
        ours = await http.get(settings.profile_url, follow_redirects=False)
        print(f"our profile:    HTTP {ours.status_code}, cache-control={ours.headers.get('cache-control')}")
        client = MerchantClient(settings.merchant_url, settings.profile_url, key, http)
        profile = await client.merchant_profile()
        print(f"merchant:       ucp {profile['ucp']['version']}, kids={[k.get('kid') for k in profile.get('keys', [])]}")
        try:
            products = (await client.search(query)).get("products") or []
            print(f"search:         verified, {len(products)} products")
            if not products:
                return 1
            product = (await client.get_product(products[0]["id"]))["product"]
            variant = next((v for v in product["variants"] if (v.get("availability") or {}).get("available")), product["variants"][0])
            print(f"product:        verified, {product['id']} variant {variant['id']}")
            items = [{"item_id": variant["id"], "quantity": 1}]
            created = await client.create_checkout(create_body(items, "smoke@example.com", TEST_BUYER))
            print(f"checkout:       {created['id']} {created['status']}")
            group = shipping_group(created) or {}
            options = group.get("options") or []
            if options:
                updated = await client.update_checkout(created["id"], update_body(items, "smoke@example.com", TEST_BUYER, options[0]["id"], group.get("id"), None))
                print(f"update:         {updated['status']} (option {options[0]['id']})")
                for message in updated.get("messages") or []:
                    print(f"                {message.get('type')} {message.get('code')}: {message.get('content')}")
            canceled = await client.cancel_checkout(created["id"])
            print(f"cancel:         {canceled['status']}")
        except MerchantError as error:
            print(f"merchant said:  {type(error).__name__} {error}")
            return 1
        return 0


if __name__ == "__main__":
    sys.exit(asyncio.run(main(sys.argv[1] if len(sys.argv) > 1 else "საფერავი")))
