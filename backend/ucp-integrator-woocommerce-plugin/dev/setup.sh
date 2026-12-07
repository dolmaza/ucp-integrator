#!/bin/sh
# Installs WordPress + WooCommerce, the companion plugin and a small GEL catalog. Safe to rerun:
#   MSYS_NO_PATHCONV=1 docker compose run --rm cli sh /setup.sh
set -e
URL="${SITE_URL:-http://localhost:8095}"
cd /var/www/html
wp config set WP_MEMORY_LIMIT 512M --quiet 2>/dev/null || true
wp core is-installed 2>/dev/null || wp core install --url="$URL" --title="UCP Woo Shop" \
  --admin_user=admin --admin_password=admin --admin_email=admin@shop.test --skip-email
wp rewrite structure '/%postname%/' --quiet
# Pinned so CI runs are reproducible; bump together with the recorded fixture (WooCommerceLiveTests).
wp plugin is-installed woocommerce || wp plugin install woocommerce --version="${WOOCOMMERCE_VERSION:-11.3.1}"
wp plugin activate woocommerce
# WooCommerce's onboarding wizard redirects on the next admin load (wp plugin activate is one), which ends wp-cli
# before it activates anything: a fresh shop silently kept the companion plugin inactive.
wp transient delete _wc_activation_redirect --quiet || true
wp config set WP_ENVIRONMENT_TYPE local --quiet
wp plugin activate ucp-integrator-connector
wp plugin is-active ucp-integrator-connector || { echo "The companion plugin did not activate" >&2; exit 1; }
# The secret the integrator's dev configuration holds too (connector HMAC key), and the one its order webhooks are signed with (platform webhook secret).
wp option update ucp_integrator_secret "${UCP_SECRET:-ucp-woo-dev-secret-0123456789abcdef0123456789}" --quiet
wp option update ucp_integrator_webhook_secret "${UCP_WEBHOOK_SECRET:-ucp-woo-dev-webhook-secret-0123456789abcdef}" --quiet
wp option update ucp_integrator_webhook_url "${UCP_WEBHOOK_URL:-http://host.docker.internal:8080/platform/webhooks/orders}" --quiet
wp option update woocommerce_currency GEL --quiet
wp option update woocommerce_default_country GE --quiet
wp option update woocommerce_coming_soon no --quiet
wp option update woocommerce_enable_guest_checkout yes --quiet
wp option update woocommerce_calc_taxes no --quiet
wp option update woocommerce_onboarding_profile '{"skipped":true}' --format=json --quiet
# Gateways: cash on delivery, and "cheque" as a stand-in for a redirect gateway such as BOG or TBC.
wp option update woocommerce_cod_settings '{"enabled":"yes","title":"Cash on delivery","enable_for_methods":[],"enable_for_virtual":"yes"}' --format=json --quiet
wp option update woocommerce_cheque_settings '{"enabled":"yes","title":"Check payments"}' --format=json --quiet

sku_id() { wp wc product list --user=admin --sku="$1" --field=id; }
[ -n "$(sku_id HONEY-500)" ] || wp wc product create --user=admin --name="Georgian Honey 500g" --sku=HONEY-500 \
  --regular_price=24.50 --manage_stock=true --stock_quantity=50 --description="Mountain honey from Kakheti." --porcelain
[ -n "$(sku_id CHURCH-1)" ] || wp wc product create --user=admin --name="Churchkhela" --sku=CHURCH-1 \
  --regular_price=6.00 --manage_stock=true --stock_quantity=200 --porcelain
if [ -z "$(sku_id SAPERAVI)" ]; then
  V=$(wp wc product create --user=admin --name="Saperavi Wine" --type=variable --sku=SAPERAVI \
    --attributes='[{"name":"Vintage","visible":true,"variation":true,"options":["2021","2022"]}]' --porcelain)
  wp wc product_variation create "$V" --user=admin --sku=SAPERAVI-2021 --regular_price=45.00 --manage_stock=true \
    --stock_quantity=10 --attributes='[{"name":"Vintage","option":"2021"}]' --porcelain
  wp wc product_variation create "$V" --user=admin --sku=SAPERAVI-2022 --regular_price=38.00 --manage_stock=true \
    --stock_quantity=10 --attributes='[{"name":"Vintage","option":"2022"}]' --porcelain
fi
[ -n "$(wp wc shop_coupon list --user=admin --code=welcome10 --field=id)" ] || \
  wp wc shop_coupon create --user=admin --code=WELCOME10 --discount_type=percent --amount=10 --porcelain
[ -n "$(wp wc shop_coupon list --user=admin --code=supra20 --field=id)" ] || \
  wp wc shop_coupon create --user=admin --code=SUPRA20 --discount_type=percent --amount=20 --porcelain
# Out of stock, for the conformance suite's out_of_stock_item.
[ -n "$(sku_id SULGUNI-1KG)" ] || wp wc product create --user=admin --name="Sulguni 1 kg" --sku=SULGUNI-1KG \
  --regular_price=18.00 --manage_stock=true --stock_quantity=0 --porcelain
if [ -z "$(wp wc shipping_zone list --user=admin --field=name | grep Georgia)" ]; then
  Z=$(wp wc shipping_zone create --user=admin --name=Georgia --porcelain)
  wp eval "\$z = new WC_Shipping_Zone($Z); \$z->add_location('GE', 'country'); \$z->save();"
  wp wc shipping_zone_method create "$Z" --user=admin --method_id=flat_rate --settings='{"cost":"5.00","title":"Courier"}' --porcelain
  wp wc shipping_zone_method create "$Z" --user=admin --method_id=local_pickup --settings='{"title":"Pickup in Tbilisi"}' --porcelain
fi
wp user get shopper --field=ID 2>/dev/null || {
  wp user create shopper shopper@shop.test --role=customer --user_pass=shopper --first_name=Nino --last_name=Beridze --porcelain
  wp user meta update shopper billing_phone "+995555123456" --quiet
}
# A saved card at the dev test gateway (mu-plugins/ucp-test-gateway.php) for the saved-card payment path.
SHOPPER=$(wp user get shopper --field=ID)
if [ -z "$(wp eval "echo count(WC_Payment_Tokens::get_customer_tokens($SHOPPER, 'ucp_test_card'));" | grep -v '^0$')" ]; then
  wp eval "\$t = new WC_Payment_Token_CC(); \$t->set_token('tok_visa_4242'); \$t->set_gateway_id('ucp_test_card'); \$t->set_card_type('visa'); \$t->set_last4('4242'); \$t->set_expiry_month('12'); \$t->set_expiry_year('2030'); \$t->set_user_id($SHOPPER); \$t->set_default(true); \$t->save(); echo \$t->get_id();"
fi
echo "ready: $URL"
