<?php
/**
 * Plugin Name: UCP test gateway (development only)
 * Description: A card gateway that pays without a bank, supports saved cards, and accepts wallet tokens through the
 *              connector's filter. Mounted only by dev/docker-compose.yml; never shipped in the plugin zip.
 *
 * Tokens and cards: a wallet token ending in 0002 or containing "declined" (the UCP conformance suite's tok_declined),
 * or a saved card ending in 0002, is declined; anything else is paid.
 */

defined( 'ABSPATH' ) || exit;

add_action(
	'plugins_loaded',
	static function () {
		if ( ! class_exists( 'WC_Payment_Gateway_CC' ) ) {
			return;
		}

		final class UCP_Test_Card_Gateway extends WC_Payment_Gateway_CC {
			public function __construct() {
				$this->id                 = 'ucp_test_card';
				$this->method_title       = 'UCP test card';
				$this->method_description = 'Development gateway: pays without a bank.';
				$this->title              = 'Test card';
				$this->has_fields         = true;
				$this->supports           = array( 'products', 'tokenization' );
				$this->enabled            = 'yes';
			}

			public function process_payment( $order_id ) {
				$order    = wc_get_order( $order_id );
				$token_id = isset( $_POST[ 'wc-' . $this->id . '-payment-token' ] ) ? absint( $_POST[ 'wc-' . $this->id . '-payment-token' ] ) : 0; // phpcs:ignore
				$token    = $token_id ? WC_Payment_Tokens::get( $token_id ) : null;
				if ( $token instanceof WC_Payment_Token_CC && '0002' === $token->get_last4() ) {
					wc_add_notice( 'The card was declined.', 'error' );
					return array( 'result' => 'failure' );
				}

				$order->payment_complete( 'test_' . wp_generate_password( 10, false ) );
				return array(
					'result'   => 'success',
					'redirect' => $this->get_return_url( $order ),
				);
			}
		}

		add_filter( 'woocommerce_payment_gateways', static fn( $gateways ) => array_merge( $gateways, array( 'UCP_Test_Card_Gateway' ) ) );

		add_filter(
			'ucp_integrator_pay_with_wallet_token',
			static function ( $result, $order, $provider, $token ) {
				if ( str_ends_with( $token, '0002' ) || str_contains( $token, 'declined' ) ) {
					wc_add_notice( 'The wallet payment was declined.', 'error' );
					return array( 'result' => 'failure' );
				}

				$order->set_payment_method( 'ucp_test_card' );
				$order->payment_complete( 'wallet_' . wp_generate_password( 10, false ) );
				return array(
					'result'   => 'success',
					'redirect' => $order->get_checkout_order_received_url(),
				);
			},
			10,
			4
		);
	}
);

// The integrator runs on the developer's machine (host.docker.internal), which WordPress's safe HTTP API refuses.
add_filter( 'http_request_host_is_external', static fn( $external, $host ) => $external || 'host.docker.internal' === $host, 10, 2 );
