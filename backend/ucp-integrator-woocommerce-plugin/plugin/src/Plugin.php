<?php
/**
 * Plugin wiring.
 *
 * @package UcpIntegrator\Connector
 */

namespace UcpIntegrator\Connector;

/**
 * Hooks every part of the plugin.
 */
final class Plugin {

	/**
	 * Called once from the main plugin file.
	 */
	public static function boot(): void {
		register_activation_hook( UCP_INTEGRATOR_CONNECTOR_FILE, array( Settings::class, 'activate' ) );

		add_action(
			'plugins_loaded',
			static function (): void {
				if ( ! class_exists( 'WooCommerce' ) ) {
					return;
				}

				Settings::register();
				RestApi::register();
				StoreApiExtension::register();
				Payments::register();
				Webhooks::register();
				AddressLocale::register();
			}
		);

		// Order placement reads the Store API cart named by the request's Cart-Token header. WooCommerce picks the
		// session handler before routing, so the choice is made here from the URL.
		add_filter(
			'woocommerce_session_handler',
			static function ( $handler ) {
				return RestApi::is_current_request() && ! empty( $_SERVER['HTTP_CART_TOKEN'] ) && class_exists( \Automattic\WooCommerce\StoreApi\SessionHandler::class )
					? \Automattic\WooCommerce\StoreApi\SessionHandler::class
					: $handler;
			}
		);
	}
}
