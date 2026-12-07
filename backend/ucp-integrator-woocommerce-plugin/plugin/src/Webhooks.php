<?php
/**
 * Order webhooks.
 *
 * @package UcpIntegrator\Connector
 */

namespace UcpIntegrator\Connector;

use WC_Order;

/**
 * Tells the integrator when one of its orders changes status. The body names the order and nothing else personal:
 * the integrator reads the order back (ADR-0014). A failed send is retried a few times through Action Scheduler;
 * the integrator's polling covers anything still missed.
 */
final class Webhooks {

	public const SIGNATURE_HEADER = 'X-UCP-Signature';
	public const TIMESTAMP_HEADER = 'X-UCP-Timestamp';

	private const RETRY_HOOK   = 'ucp_integrator_send_webhook';
	private const MAX_ATTEMPTS = 5;

	/** Events collected during this request, sent once it has finished its work. */
	private static array $pending = array();

	/**
	 * Hooks status changes and the retry action.
	 */
	public static function register(): void {
		add_action( 'woocommerce_order_status_changed', array( self::class, 'status_changed' ), 20, 4 );
		add_action( 'woocommerce_order_refunded', array( self::class, 'refunded' ), 20, 1 );
		add_action( self::RETRY_HOOK, array( self::class, 'retry' ), 10, 2 );
	}

	/**
	 * Queues an event for an order of the integrator's.
	 *
	 * @param int           $order_id Order id.
	 * @param string        $from     Old status.
	 * @param string        $to       New status.
	 * @param WC_Order|null $order    The order.
	 */
	public static function status_changed( $order_id, $from, $to, $order = null ): void {
		$order = $order instanceof WC_Order ? $order : wc_get_order( $order_id );
		if ( ! $order instanceof WC_Order || Orders::CREATED_VIA !== $order->get_created_via() || '' === Settings::webhook_url() ) {
			return;
		}

		if ( array() === self::$pending ) {
			add_action( 'shutdown', array( self::class, 'flush' ), 5 );
		}

		self::$pending[ (string) $order->get_id() ] = self::body( $order, (string) $to );
	}

	/**
	 * A partial refund keeps the status but is still news to the integrator.
	 *
	 * @param int $order_id Order id.
	 */
	public static function refunded( $order_id ): void {
		$order = wc_get_order( $order_id );
		if ( $order instanceof WC_Order ) {
			self::status_changed( $order_id, $order->get_status(), $order->get_status(), $order );
		}
	}

	/**
	 * Sends what this request collected, after the response so the shopper never waits on it.
	 */
	public static function flush(): void {
		if ( function_exists( 'fastcgi_finish_request' ) ) {
			fastcgi_finish_request();
		}

		foreach ( self::$pending as $body ) {
			if ( ! self::send( $body ) ) {
				self::schedule_retry( $body, 1 );
			}
		}

		self::$pending = array();
	}

	/**
	 * Action Scheduler retry.
	 *
	 * @param string $body    The exact body to resend (its signature is recomputed, its content is not).
	 * @param int    $attempt How many sends have failed so far.
	 */
	public static function retry( $body, $attempt ): void {
		if ( ! self::send( (string) $body ) ) {
			self::schedule_retry( (string) $body, (int) $attempt + 1 );
		}
	}

	/**
	 * The webhook body.
	 */
	public static function body( WC_Order $order, string $status ): string {
		return (string) wp_json_encode(
			array(
				'event_id'    => wp_generate_uuid4(),
				'order_id'    => (string) $order->get_id(),
				'status'      => $status,
				'occurred_at' => gmdate( DATE_ATOM ),
			)
		);
	}

	/**
	 * One signed POST. True on a 2xx answer.
	 */
	private static function send( string $body ): bool {
		$url    = Settings::webhook_url();
		$secret = Settings::webhook_secret();
		if ( '' === $url || '' === $secret ) {
			return true; // Turned off since: nothing to retry.
		}

		// Signed with the time of this send, not of the event: a retry is fresh, a copy sent later by someone else is not.
		$timestamp = (string) time();

		// The destination is the shop admin's own setting, and the integrator often runs on a private network or on a
		// port WordPress's safe HTTP API refuses. That one host and port are trusted for this request only; redirects
		// stay off, so nothing else can be reached through it.
		$host        = (string) wp_parse_url( $url, PHP_URL_HOST );
		$port        = (int) wp_parse_url( $url, PHP_URL_PORT );
		$allow_host  = static fn( $external, $candidate ) => $external || ( '' !== $host && 0 === strcasecmp( (string) $candidate, $host ) );
		$allow_port  = static fn( $ports ) => $port > 0 ? array_merge( (array) $ports, array( $port ) ) : $ports;
		add_filter( 'http_request_host_is_external', $allow_host, 10, 2 );
		add_filter( 'http_allowed_safe_ports', $allow_port );

		$response = wp_safe_remote_post(
			$url,
			array(
				'timeout'     => 5,
				'redirection' => 0,
				'headers'     => array(
					'Content-Type'         => 'application/json',
					self::TIMESTAMP_HEADER => $timestamp,
					self::SIGNATURE_HEADER => Signature::webhook_header( $body, $secret, $timestamp ),
					'User-Agent'           => 'UCP-Integrator-Connector/' . UCP_INTEGRATOR_CONNECTOR_VERSION,
				),
				'body'        => $body,
			)
		);

		remove_filter( 'http_request_host_is_external', $allow_host, 10 );
		remove_filter( 'http_allowed_safe_ports', $allow_port );

		$code = is_wp_error( $response ) ? 0 : (int) wp_remote_retrieve_response_code( $response );
		if ( $code < 200 || $code >= 300 ) {
			$reason = is_wp_error( $response ) ? $response->get_error_message() : 'HTTP ' . $code;
			wc_get_logger()->warning( 'Order webhook to the integrator failed: ' . $reason, array( 'source' => 'ucp-integrator' ) );
			return false;
		}

		return true;
	}

	/**
	 * Backs off 1, 4, 9 and 16 minutes.
	 */
	private static function schedule_retry( string $body, int $attempt ): void {
		if ( $attempt >= self::MAX_ATTEMPTS || ! function_exists( 'as_schedule_single_action' ) ) {
			return;
		}

		as_schedule_single_action( time() + 60 * $attempt * $attempt, self::RETRY_HOOK, array( $body, $attempt ), 'ucp-integrator' );
	}
}
