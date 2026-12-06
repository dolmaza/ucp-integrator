=== UCP Integrator Connector ===
Contributors: ucpintegrator
Tags: woocommerce, ai, agents, ucp, checkout
Requires at least: 6.6
Tested up to: 7.1
Requires PHP: 8.1
WC requires at least: 9.0
WC tested up to: 11.3
Stable tag: 0.1.0
License: GPLv2 or later
License URI: https://www.gnu.org/licenses/gpl-2.0.html

Lets the UCP Integrator gateway sell this shop's products to AI shopping agents through the Universal Commerce Protocol.

== Description ==

The UCP Integrator is a gateway that puts a shop in front of AI shopping agents (Universal Commerce Protocol, with
AP2 payment mandates). It reads the catalog and builds carts through WooCommerce's own Store API. This plugin adds
what the Store API lacks, for the gateway only:

* placing a pending order from a Store API cart, holding its stock until it is paid or cancelled;
* paying it through the shop's own payment plugins: the pay-for-order page (any gateway, such as Bank of Georgia,
  TBC or Flitt), cash on delivery, saved cards of gateways that support them, and wallet tokens where a payment
  plugin accepts them;
* finding a registered customer by billing phone, with their addresses and saved cards, for identity linking;
* order status changes, as signed webhooks to the gateway and as a feed it can poll;
* product variations with prices, cart line product ids, and a buyer's personal ID and a delivery address's district
  and landmark, in the Store API's responses.

Every call from the gateway is signed with HMAC-SHA256 under a secret shared with it, and only orders the gateway
placed are visible through it. The plugin never sees card numbers: payment stays with the shop's payment plugins.

== Installation ==

1. Upload the zip under Plugins > Add New > Upload Plugin, and activate it. WooCommerce must be active.
2. Open WooCommerce > UCP Integrator. Copy the shared secret (or set your own, or define UCP_INTEGRATOR_SECRET in
   wp-config.php) and enter the gateway's order webhook URL.
3. In the gateway's console, start a connector from the "WooCommerce" template, set its base URL to this site,
   store the secret as "woocommerce-connector-secret" and as the platform webhook secret, run the full test and publish.

Permalinks must not be "Plain", so that /wp-json/ URLs work.

== Frequently Asked Questions ==

= Which payment methods can agents use? =

Always the pay-for-order page, where the shopper finishes with any gateway the shop has, and cash on delivery if it is
enabled. Saved cards and wallet tokens depend on the payment plugins: see the plugin's capabilities report in the
gateway's console.

= Why are region and postcode optional for Georgian addresses? =

WooCommerce has no address rules for Georgia and otherwise requires both. The setting can be turned off.

== Changelog ==

= 0.1.0 =
* First release.
