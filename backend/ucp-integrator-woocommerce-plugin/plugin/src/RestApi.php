<?php
/**
 * The connector API.
 *
 * @package UcpIntegrator\Connector
 */

namespace UcpIntegrator\Connector;

use WP_Error;
use WP_REST_Request;
use WP_REST_Server;

/**
 * Routes under /wp-json/ucp-integrator/v1, every one authenticated by the integrator's HMAC signature. Nothing here
 * is reachable with a WordPress login: the integrator is the only client.
 */
final class RestApi {

	public const NAMESPACE        = 'ucp-integrator/v1';
	public const SIGNATURE_HEADER = 'X-UCP-Signature';
	public const TIMESTAMP_HEADER = 'X-UCP-Timestamp';

	/**
	 * Hooks the routes.
	 */
	public static function register(): void {
		add_action( 'rest_api_init', array( self::class, 'routes' ) );
	}

	/**
	 * Declares the routes.
	 */
	public static function routes(): void {
		$id = '(?P<id>\d+)';
		self::route( '/capabilities', WP_REST_Server::READABLE, array( Payments::class, 'capabilities' ) );
		self::route( '/orders', WP_REST_Server::CREATABLE, array( Orders::class, 'place_from_cart' ) );
		self::route( '/orders', WP_REST_Server::READABLE, array( Orders::class, 'list_for_customer' ) );
		self::route( '/orders/changes', WP_REST_Server::READABLE, array( Orders::class, 'changes' ) );
		self::route( "/orders/{$id}", WP_REST_Server::READABLE, array( Orders::class, 'get' ) );
		self::route( "/orders/{$id}/cancel", WP_REST_Server::CREATABLE, array( Orders::class, 'cancel' ) );
		self::route( "/orders/{$id}/pay", WP_REST_Server::CREATABLE, array( Payments::class, 'pay' ) );
		self::route( "/orders/{$id}/pay-with-token", WP_REST_Server::CREATABLE, array( Payments::class, 'pay_with_token' ) );
		self::route( '/customers', WP_REST_Server::READABLE, array( Customers::class, 'find_by_phone' ) );
		self::route( "/customers/{$id}/addresses", WP_REST_Server::READABLE, array( Customers::class, 'addresses' ) );
		self::route( "/customers/{$id}/payment-tokens", WP_REST_Server::READABLE, array( Customers::class, 'payment_tokens' ) );
	}

	/**
	 * Whether a request is a signed call from the integrator.
	 *
	 * @return true|WP_Error
	 */
	public static function authenticate( WP_REST_Request $request ) {
		$secret = Settings::secret();
		if ( '' === $secret ) {
			return new WP_Error( 'not_configured', 'The UCP Integrator Connector has no shared secret.', array( 'status' => 503 ) );
		}

		$uri   = isset( $_SERVER['REQUEST_URI'] ) ? (string) wp_unslash( $_SERVER['REQUEST_URI'] ) : ''; // phpcs:ignore WordPress.Security.ValidatedSanitizedInput.InputNotSanitized -- compared byte for byte, never output.
		$path  = (string) wp_parse_url( $uri, PHP_URL_PATH );
		$query = (string) ( wp_parse_url( $uri, PHP_URL_QUERY ) ?? '' );
		$valid = Signature::verify_request(
			$request->get_header( self::SIGNATURE_HEADER ),
			$request->get_header( self::TIMESTAMP_HEADER ),
			$request->get_method(),
			$path,
			$query,
			$request->get_body(),
			$secret,
			time()
		);

		return $valid ? true : new WP_Error( 'unauthorized', 'The request signature is missing, wrong or expired.', array( 'status' => 401 ) );
	}

	/**
	 * Whether the current HTTP request is for this API (before WordPress has routed it).
	 */
	public static function is_current_request(): bool {
		$uri = isset( $_SERVER['REQUEST_URI'] ) ? (string) wp_unslash( $_SERVER['REQUEST_URI'] ) : ''; // phpcs:ignore WordPress.Security.ValidatedSanitizedInput.InputNotSanitized -- only matched.
		return str_contains( $uri, '/' . self::NAMESPACE . '/' ) || str_contains( rawurldecode( $uri ), 'rest_route=/' . self::NAMESPACE . '/' );
	}

	/**
	 * A WP_Error the integrator's error rules match on: "code" in the body, the HTTP status alongside.
	 */
	public static function error( string $code, string $message, int $status ): WP_Error {
		return new WP_Error( $code, $message, array( 'status' => $status ) );
	}

	/**
	 * Registers one signed route.
	 *
	 * @param string   $path     Route path.
	 * @param string   $methods  HTTP methods.
	 * @param callable $callback Handler.
	 */
	private static function route( string $path, string $methods, callable $callback ): void {
		register_rest_route(
			self::NAMESPACE,
			$path,
			array(
				'methods'             => $methods,
				'callback'            => $callback,
				'permission_callback' => array( self::class, 'authenticate' ),
			)
		);
	}
}
