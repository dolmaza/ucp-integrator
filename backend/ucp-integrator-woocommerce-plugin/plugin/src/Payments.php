<?php
/**
 * Payments.
 *
 * @package UcpIntegrator\Connector
 */

namespace UcpIntegrator\Connector;

use Throwable;
use WC_Order;
use WC_Payment_Gateway;
use WC_Payment_Tokens;
use WP_Error;
use WP_REST_Request;
use WP_REST_Response;

/**
 * Pays orders through the shop's own payment plugins (ADR-0005): the integrator never sees a card.
 *
 * - hostedPage: the shopper finishes on the shop's pay-for-order page, where every installed gateway works
 *   (Bank of Georgia, TBC, Flitt, …). Afterwards the gateway's return URL leads back to the integrator.
 * - cashOnDelivery: WooCommerce's "cod" gateway.
 * - walletToken: only when a plugin answers the ucp_integrator_pay_with_wallet_token filter (no Georgian gateway
 *   plugin takes an external Google Pay token today).
 * - savedToken: a WooCommerce payment token of the order's customer, charged by its gateway as at a checkout where
 *   the shopper picked the saved card.
 */
final class Payments {

	private const RETURN_URL_META = '_ucp_integrator_return_url';

	/**
	 * Hooks the return-URL override.
	 */
	public static function register(): void {
		add_filter( 'woocommerce_get_return_url', array( self::class, 'return_url' ), 20, 2 );
	}

	/**
	 * Sends the shopper back to the integrator after a hosted payment of one of its orders.
	 *
	 * @param string        $url   The shop's thank-you page.
	 * @param WC_Order|null $order The order paid.
	 */
	public static function return_url( $url, $order ) {
		if ( $order instanceof WC_Order && Orders::CREATED_VIA === $order->get_created_via() ) {
			$back = (string) $order->get_meta( self::RETURN_URL_META );
			if ( '' !== $back ) {
				return $back;
			}
		}

		return $url;
	}

	/**
	 * GET /capabilities: what this shop can do for each payment path, for the integrator's operator.
	 */
	public static function capabilities(): WP_REST_Response {
		$gateways = self::enabled_gateways();
		$tokenize = array_values( array_filter( $gateways, static fn( WC_Payment_Gateway $g ) => $g->supports( 'tokenization' ) ) );

		return new WP_REST_Response(
			array(
				'plugin_version'   => UCP_INTEGRATOR_CONNECTOR_VERSION,
				'currency'         => get_woocommerce_currency(),
				'currency_decimals' => wc_get_price_decimals(),
				'gateways'         => array_values(
					array_map(
						static fn( WC_Payment_Gateway $g ) => array(
							'id'           => $g->id,
							'title'        => wp_strip_all_tags( $g->get_title() ),
							'tokenization' => $g->supports( 'tokenization' ),
						),
						$gateways
					)
				),
				'payment_paths'    => array(
					'hosted_page'      => array() !== $gateways,
					'cash_on_delivery' => isset( $gateways['cod'] ),
					'wallet_token'     => has_filter( 'ucp_integrator_pay_with_wallet_token' ),
					'saved_token'      => array() !== $tokenize,
				),
			)
		);
	}

	/**
	 * POST /orders/{id}/pay {type, token?, provider?, return_url?}.
	 *
	 * @return WP_REST_Response|WP_Error
	 */
	public static function pay( WP_REST_Request $request ) {
		self::load_session();
		$order = Orders::find( (int) $request['id'] );
		if ( ! $order instanceof WC_Order ) {
			return $order;
		}

		$settled = self::settled( $order );
		if ( null !== $settled ) {
			return $settled;
		}

		$type = (string) $request->get_param( 'type' );
		switch ( $type ) {
			case 'hostedPage':
				return self::hosted_page( $order, (string) $request->get_param( 'return_url' ) );
			case 'cashOnDelivery':
				$gateways = self::enabled_gateways();
				if ( ! isset( $gateways['cod'] ) ) {
					return RestApi::error( 'payment_method_unavailable', 'Cash on delivery is not enabled in this shop.', 422 );
				}

				return self::charge( $order, $gateways['cod'] );
			case 'walletToken':
				return self::wallet_token( $order, (string) $request->get_param( 'provider' ), (string) $request->get_param( 'token' ) );
			default:
				return RestApi::error( 'invalid_payment_type', 'Unknown payment type.', 422 );
		}
	}

	/**
	 * POST /orders/{id}/pay-with-token {token_id}: charges a saved card of the order's customer.
	 *
	 * @return WP_REST_Response|WP_Error
	 */
	public static function pay_with_token( WP_REST_Request $request ) {
		self::load_session();
		$order = Orders::find( (int) $request['id'] );
		if ( ! $order instanceof WC_Order ) {
			return $order;
		}

		$settled = self::settled( $order );
		if ( null !== $settled ) {
			return $settled;
		}

		$token = WC_Payment_Tokens::get( (int) $request->get_param( 'token_id' ) );
		$owner = null !== $token ? $token->get_user_id() : 0;
		if ( $owner <= 0 || ( $order->get_customer_id() > 0 && $order->get_customer_id() !== $owner ) ) {
			// A card of someone other than the order's customer is reported exactly like a missing one.
			return RestApi::error( 'token_not_found', 'No such saved payment method for this customer.', 404 );
		}

		if ( 0 === $order->get_customer_id() ) {
			// Agent carts are guest carts. The integrator charges a saved card only for the buyer it linked by phone
			// (ADR-0006, ADR-0008), so the order is that buyer's.
			$order->set_customer_id( $owner );
			$order->save();
		}

		$gateways = self::enabled_gateways();
		$gateway  = $gateways[ $token->get_gateway_id() ] ?? null;
		if ( ! $gateway instanceof WC_Payment_Gateway || ! $gateway->supports( 'tokenization' ) ) {
			return RestApi::error( 'payment_method_unavailable', 'The gateway of this saved card is not available.', 422 );
		}

		// The convention every tokenizing gateway reads at checkout when the shopper picks a saved card.
		$field          = 'wc-' . $gateway->id . '-payment-token';
		$previous_post  = $_POST; // phpcs:ignore WordPress.Security.NonceVerification.Missing -- signed integrator request, not a form post.
		$previous_user  = get_current_user_id();
		$_POST[ $field ] = (string) $token->get_id();
		$_POST['payment_method'] = $gateway->id;
		// Gateways check that a saved card belongs to the current user, as it does at a logged-in checkout.
		wp_set_current_user( $owner );
		try {
			return self::charge( $order, $gateway );
		} finally {
			wp_set_current_user( $previous_user );
			$_POST = $previous_post; // phpcs:ignore WordPress.Security.NonceVerification.Missing
		}
	}

	/**
	 * The answer for an order that is past payment, so a retried call repeats the first one's outcome; null for an
	 * order still waiting to be paid.
	 *
	 * @return WP_REST_Response|WP_Error|null
	 */
	private static function settled( WC_Order $order ) {
		if ( OrderView::paid( $order ) ) {
			return self::outcome( $order, PaymentResult::interpret( null, true, $order->get_status(), '', null ) );
		}

		if ( $order->needs_payment() ) {
			return null;
		}

		if ( in_array( $order->get_status(), array( 'on-hold', 'processing', 'completed' ), true ) ) {
			// Accepted for later collection (cash on delivery, bank transfer).
			return self::outcome( $order, array( 'status' => PaymentResult::DEFERRED, 'redirect_url' => null, 'message' => null ) );
		}

		return RestApi::error( 'order_not_payable', sprintf( 'The order is %s.', $order->get_status() ), 409 );
	}

	/**
	 * Hands the shopper to the shop's pay-for-order page.
	 *
	 * @return WP_REST_Response|WP_Error
	 */
	private static function hosted_page( WC_Order $order, string $return_url ) {
		if ( '' !== $return_url ) {
			$scheme = wp_parse_url( $return_url, PHP_URL_SCHEME );
			if ( false === filter_var( $return_url, FILTER_VALIDATE_URL ) || ! in_array( $scheme, array( 'https', 'http' ), true ) ) {
				return RestApi::error( 'invalid_return_url', 'The return URL is not a valid URL.', 422 );
			}

			$order->update_meta_data( self::RETURN_URL_META, esc_url_raw( $return_url ) );
			$order->save();
		}

		return self::outcome(
			$order,
			array(
				'status'       => PaymentResult::REDIRECT,
				'redirect_url' => $order->get_checkout_payment_url(),
				'message'      => null,
			)
		);
	}

	/**
	 * Passes a wallet token to whichever plugin claims the provider.
	 *
	 * @return WP_REST_Response|WP_Error
	 */
	private static function wallet_token( WC_Order $order, string $provider, string $token ) {
		if ( '' === $token ) {
			return RestApi::error( 'invalid_payment_token', 'A wallet token is required.', 422 );
		}

		/**
		 * Lets a payment plugin charge a wallet token (Google Pay, Apple Pay) for an order.
		 *
		 * @param array|null $result   Null when no plugin handles it; otherwise a process_payment() style result.
		 * @param WC_Order   $order    The order.
		 * @param string     $provider The wallet, e.g. "google_pay".
		 * @param string     $token    The wallet's payment token.
		 */
		$result = apply_filters( 'ucp_integrator_pay_with_wallet_token', null, $order, $provider, $token );
		if ( null === $result ) {
			return RestApi::error( 'payment_method_unavailable', 'No payment plugin in this shop accepts wallet tokens.', 422 );
		}

		$order = wc_get_order( $order->get_id() );
		return self::outcome( $order, PaymentResult::interpret( is_array( $result ) ? $result : null, OrderView::paid( $order ), $order->get_status(), self::thank_you_url( $order ), self::last_error() ) );
	}

	/**
	 * Runs a gateway's process_payment() for the order and reads what happened.
	 *
	 * @return WP_REST_Response
	 */
	private static function charge( WC_Order $order, WC_Payment_Gateway $gateway ) {
		$order->set_payment_method( $gateway );
		$order->save();
		wc_clear_notices();
		$result = null;
		try {
			$result = $gateway->process_payment( $order->get_id() );
		} catch ( Throwable $e ) {
			wc_add_notice( $e->getMessage(), 'error' );
		}

		$order = wc_get_order( $order->get_id() );
		return self::outcome( $order, PaymentResult::interpret( is_array( $result ) ? $result : null, OrderView::paid( $order ), $order->get_status(), self::thank_you_url( $order ), self::last_error() ) );
	}

	/**
	 * Where the gateway would send a shopper whose payment is complete.
	 */
	private static function thank_you_url( WC_Order $order ): string {
		return self::return_url( $order->get_checkout_order_received_url(), $order );
	}

	/**
	 * The gateway's error notice, if it left one.
	 */
	private static function last_error(): ?string {
		$errors = function_exists( 'wc_get_notices' ) ? wc_get_notices( 'error' ) : array();
		wc_clear_notices();
		if ( array() === $errors ) {
			return null;
		}

		$last = end( $errors );
		return wp_strip_all_tags( is_array( $last ) ? (string) ( $last['notice'] ?? '' ) : (string) $last );
	}

	/**
	 * @param array{status:string,redirect_url:?string,message:?string} $outcome The interpreted result.
	 */
	private static function outcome( WC_Order $order, array $outcome ): WP_REST_Response {
		return new WP_REST_Response(
			$outcome + array(
				'transaction_id' => $order->get_transaction_id() ? $order->get_transaction_id() : null,
				'order'          => OrderView::of( $order ),
			)
		);
	}

	/**
	 * Gateways expect a frontend request: a session for their notices and a cart to empty after payment. REST
	 * requests have neither until asked.
	 */
	private static function load_session(): void {
		if ( null === WC()->session || null === WC()->cart ) {
			wc_load_cart();
		}
	}

	/**
	 * The shop's enabled gateways, by id.
	 *
	 * @return array<string,WC_Payment_Gateway>
	 */
	private static function enabled_gateways(): array {
		$gateways = WC()->payment_gateways() ? WC()->payment_gateways()->payment_gateways() : array();
		return array_filter( $gateways, static fn( $g ) => $g instanceof WC_Payment_Gateway && 'yes' === $g->enabled );
	}
}
