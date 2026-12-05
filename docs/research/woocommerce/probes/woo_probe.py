"""Walks the WooCommerce connector flow against the dev shop (backend/ucp-integrator-woocommerce-plugin/dev):
Store API cart -> companion plugin order -> payment. Saves trimmed responses under ../samples when --save is given.

    python woo_probe.py [--base http://localhost:8095/wp-json] [--secret ...] [--save]
"""
import argparse, hashlib, hmac, json, os, sys, time, urllib.error, urllib.parse, urllib.request

p = argparse.ArgumentParser()
p.add_argument("--base", default="http://localhost:8095/wp-json")
p.add_argument("--secret", default="ucp-woo-dev-secret-0123456789abcdef0123456789")
p.add_argument("--save", action="store_true")
args = p.parse_args()
SAMPLES = os.path.join(os.path.dirname(__file__), "..", "samples")


def call(method, path, body=None, cart=None, signed=True):
    url = args.base + path
    data = json.dumps(body, separators=(",", ":")) if body is not None else ""
    headers = {"Accept": "application/json"}
    if body is not None:
        headers["Content-Type"] = "application/json"
    if cart:
        headers["Cart-Token"] = cart
    if signed:
        parsed = urllib.parse.urlsplit(url)
        ts = str(int(time.time()))
        payload = f"{ts}.{method}.{parsed.path}.{parsed.query}.{data}"
        headers["X-UCP-Timestamp"] = ts
        headers["X-UCP-Signature"] = hmac.new(args.secret.encode(), payload.encode(), hashlib.sha256).hexdigest()
    req = urllib.request.Request(url, data=data.encode() if body is not None else None, method=method, headers=headers)
    try:
        with urllib.request.urlopen(req) as r:
            return r.status, dict(r.headers), json.loads(r.read() or b"null")
    except urllib.error.HTTPError as e:
        return e.code, dict(e.headers), json.loads(e.read() or b"null")


def save(name, value):
    if args.save:
        with open(os.path.join(SAMPLES, name), "w", encoding="utf-8", newline="\n") as f:
            json.dump(value, f, indent=2, ensure_ascii=False)
            f.write("\n")


def show(label, status, body):
    print(f"{label}: {status} {json.dumps(body, ensure_ascii=True)[:300]}")


s, _, products = call("GET", "/wc/store/v1/products?per_page=5", signed=False)
show("products", s, [(x["id"], x["type"], x["prices"]["price"]) for x in products])
save("store-products.json", products)
simple = next(x for x in products if x["type"] == "simple")
variable = next((x for x in products if x["type"] == "variable"), None)
print("variable extension:", json.dumps(variable and variable["extensions"], ensure_ascii=True)[:400])

s, h, cart = call("GET", "/wc/store/v1/cart", signed=False)
token = h.get("Cart-Token")
print("cart token:", bool(token), s)
lines = [{"method": "DELETE", "path": "/wc/store/v1/cart/items"},
         {"method": "POST", "path": "/wc/store/v1/cart/add-item", "body": {"id": simple["id"], "quantity": 2}}]
if variable:
    lines.append({"method": "POST", "path": "/wc/store/v1/cart/add-item", "body": {"id": int(variable["extensions"]["ucp-integrator"]["variations"][0]["id"]), "quantity": 1}})
lines.append({"method": "POST", "path": "/wc/store/v1/cart/update-customer", "body": {}})
s, _, batch = call("POST", "/wc/store/v1/batch", {"requests": lines}, cart=token, signed=False)
show("set lines", s, [r["status"] for r in batch["responses"]])
s, _, b = call("POST", "/wc/store/v1/batch", {"requests": [
    {"method": "POST", "path": "/wc/store/v1/cart/update-customer", "body": {
        "billing_address": {"first_name": "Nino", "last_name": "Beridze", "email": "nino@example.ge", "phone": "+995555123456",
                            "address_1": "12 Rustaveli Ave", "city": "Tbilisi", "country": "GE"},
        "shipping_address": {"first_name": "Nino", "last_name": "Beridze", "phone": "+995555123456",
                             "address_1": "12 Rustaveli Ave", "city": "Tbilisi", "country": "GE"}}},
    {"method": "POST", "path": "/wc/store/v1/cart/extensions", "body": {"namespace": "ucp-integrator", "data": {"personal_id": "01001012345", "district": "Mtatsminda"}}},
]}, cart=token, signed=False)
show("buyer+address", s, [(r["status"], r["body"].get("code")) for r in b["responses"]])
cart_after = b["responses"][-1]["body"]
rates = cart_after["shipping_rates"][0]["shipping_rates"]
show("rates", s, [(r["rate_id"], r["name"], r["price"], r["method_id"]) for r in rates])
s, _, sel = call("POST", "/wc/store/v1/cart/select-shipping-rate", {"package_id": 0, "rate_id": rates[0]["rate_id"]}, cart=token, signed=False)
show("select rate", s, sel.get("totals"))
s, _, cp = call("POST", "/wc/store/v1/batch", {"requests": [{"method": "DELETE", "path": "/wc/store/v1/cart/coupons"},
    {"method": "POST", "path": "/wc/store/v1/cart/coupons", "body": {"code": "WELCOME10"}},
    {"method": "POST", "path": "/wc/store/v1/cart/update-customer", "body": {}}]}, cart=token, signed=False)
show("coupons", s, [r["status"] for r in cp["responses"]])
cart_final = cp["responses"][-1]["body"]
save("store-cart.json", cart_final)
print("cart extensions:", cart_final["extensions"], [i["extensions"] for i in cart_final["items"]])

s, _, unsigned = call("GET", "/ucp-integrator/v1/capabilities", signed=False)
show("unsigned capabilities", s, unsigned)
s, _, caps = call("GET", "/ucp-integrator/v1/capabilities")
show("capabilities", s, caps)
save("plugin-capabilities.json", caps)
s, _, order = call("POST", "/ucp-integrator/v1/orders", {}, cart=token)
show("place", s, order)
save("plugin-order.json", order)
s, _, again = call("POST", "/ucp-integrator/v1/orders", {}, cart=token)
show("place again (same order?)", s, again.get("id") == order.get("id"))
oid = order["id"]
s, _, pay = call("POST", f"/ucp-integrator/v1/orders/{oid}/pay", {"type": "hostedPage", "return_url": "https://gateway.example/checkout/return/abc"})
show("pay hosted", s, pay)
save("plugin-pay-hosted.json", pay)
s, _, pay = call("POST", f"/ucp-integrator/v1/orders/{oid}/pay", {"type": "cashOnDelivery"})
show("pay cod", s, {k: pay.get(k) for k in ("status", "message", "code")} | {"order_status": (pay.get("order") or {}).get("status")})
save("plugin-pay-cod.json", pay)
s, _, cust = call("GET", "/ucp-integrator/v1/customers?phone=%2B995555123456")
show("customer", s, cust)
cid = cust.get("id")
s, _, toks = call("GET", f"/ucp-integrator/v1/customers/{cid}/payment-tokens")
show("tokens", s, toks)
s, _, addrs = call("GET", f"/ucp-integrator/v1/customers/{cid}/addresses")
show("addresses", s, addrs)
s, _, lst = call("GET", f"/ucp-integrator/v1/orders?customer={cid}&per_page=5")
show("orders of customer", s, lst)
s, _, ch = call("GET", "/ucp-integrator/v1/orders/changes")
show("changes", s, ch)
save("plugin-changes.json", ch)
s, _, cancel = call("POST", f"/ucp-integrator/v1/orders/{oid}/cancel", {})
show("cancel processing order", s, cancel)
s, _, missing = call("GET", "/ucp-integrator/v1/orders/1")
show("foreign order", s, missing)


def fresh_order(product_id):
    _, h, _ = call("GET", "/wc/store/v1/cart", signed=False)
    t = h.get("Cart-Token")
    call("POST", "/wc/store/v1/batch", {"requests": [
        {"method": "POST", "path": "/wc/store/v1/cart/add-item", "body": {"id": product_id, "quantity": 1}},
        {"method": "POST", "path": "/wc/store/v1/cart/update-customer", "body": {
            "billing_address": {"first_name": "Nino", "last_name": "Beridze", "email": "nino@example.ge", "address_1": "1 Chavchavadze Ave", "city": "Tbilisi", "country": "GE"},
            "shipping_address": {"first_name": "Nino", "last_name": "Beridze", "address_1": "1 Chavchavadze Ave", "city": "Tbilisi", "country": "GE"}}}]}, cart=t, signed=False)
    s, _, o = call("POST", "/ucp-integrator/v1/orders", {}, cart=t)
    assert s == 201, o
    return o["id"]


oid = fresh_order(simple["id"])
s, _, pay = call("POST", f"/ucp-integrator/v1/orders/{oid}/pay", {"type": "hostedPage", "return_url": "https://gateway.example/checkout/return/abc"})
show("pay hosted", s, pay)
save("plugin-pay-hosted.json", pay)
s, _, pay = call("POST", f"/ucp-integrator/v1/orders/{oid}/pay-with-token", {"token_id": toks["tokens"][0]["id"]})
show("pay saved token", s, {k: pay.get(k) for k in ("status", "transaction_id", "message")} | {"customer": (pay.get("order") or {}).get("customer_id")})
oid = fresh_order(simple["id"])
s, _, pay = call("POST", f"/ucp-integrator/v1/orders/{oid}/pay", {"type": "walletToken", "provider": "google_pay", "token": "tok_0002"})
show("pay wallet declined", s, {k: pay.get(k) for k in ("status", "message")})
s, _, pay = call("POST", f"/ucp-integrator/v1/orders/{oid}/pay", {"type": "walletToken", "provider": "google_pay", "token": "tok_ok"})
show("pay wallet ok", s, {k: pay.get(k) for k in ("status", "transaction_id")})
oid = fresh_order(simple["id"])
s, _, c = call("POST", f"/ucp-integrator/v1/orders/{oid}/cancel", {})
show("cancel pending", s, c.get("status"))
