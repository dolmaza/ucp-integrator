<?php
/**
 * Plugin Name:       UCP Integrator Connector
 * Description:       Lets the UCP Integrator gateway place orders, take payments and follow order status in this WooCommerce shop on behalf of AI shopping agents.
 * Version:           0.2.0
 * Requires at least: 6.6
 * Requires PHP:      8.1
 * Requires Plugins:  woocommerce
 * WC requires at least: 9.0
 * Author:            UCP Integrator
 * License:           GPL-2.0-or-later
 * Text Domain:       ucp-integrator-connector
 *
 * @package UcpIntegrator\Connector
 */

defined( 'ABSPATH' ) || exit;

const UCP_INTEGRATOR_CONNECTOR_VERSION = '0.2.0';
const UCP_INTEGRATOR_CONNECTOR_FILE    = __FILE__;

require_once __DIR__ . '/src/autoload.php';

add_action(
	'before_woocommerce_init',
	static function () {
		if ( class_exists( \Automattic\WooCommerce\Utilities\FeaturesUtil::class ) ) {
			// Orders are read and written through the CRUD API only, so HPOS and the legacy tables both work.
			\Automattic\WooCommerce\Utilities\FeaturesUtil::declare_compatibility( 'custom_order_tables', __FILE__, true );
			\Automattic\WooCommerce\Utilities\FeaturesUtil::declare_compatibility( 'cart_checkout_blocks', __FILE__, true );
		}
	}
);

\UcpIntegrator\Connector\Plugin::boot();
