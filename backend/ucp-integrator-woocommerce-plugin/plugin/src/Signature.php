<?php
/**
 * HMAC-SHA256 signatures shared with the integrator.
 *
 * @package UcpIntegrator\Connector
 */

namespace UcpIntegrator\Connector;

/**
 * Pure functions: no WordPress calls, so they are unit-tested on their own.
 *
 * Requests from the integrator are signed over "{timestamp}.{METHOD}.{path}.{query}.{body}" (the connector's HMAC
 * payload template) and carry the timestamp in its own header. Webhooks to the integrator are signed over
 * "{timestamp}.{body}", sent as "sha256=<hex>" with the timestamp in its own header, so the integrator can refuse an
 * old webhook sent again.
 */
final class Signature {

	/** How far a request's timestamp may be from this server's clock, in seconds. */
	public const MAX_SKEW_SECONDS = 300;

	/**
	 * The string the integrator signs for a request.
	 */
	public static function request_payload( string $timestamp, string $method, string $path, string $query, string $body ): string {
		return $timestamp . '.' . strtoupper( $method ) . '.' . $path . '.' . $query . '.' . $body;
	}

	/**
	 * Lower-case hex HMAC-SHA256.
	 */
	public static function sign( string $payload, string $secret ): string {
		return hash_hmac( 'sha256', $payload, $secret );
	}

	/**
	 * Whether a request signature is valid and fresh. Compares in constant time.
	 *
	 * @param string|null $signature The hex signature header, as sent.
	 * @param string|null $timestamp Unix seconds, as sent.
	 * @param int         $now       This server's Unix time.
	 */
	public static function verify_request( ?string $signature, ?string $timestamp, string $method, string $path, string $query, string $body, string $secret, int $now ): bool {
		if ( '' === $secret || null === $signature || null === $timestamp || ! ctype_digit( $timestamp ) ) {
			return false;
		}

		if ( abs( $now - (int) $timestamp ) > self::MAX_SKEW_SECONDS ) {
			return false;
		}

		$expected = self::sign( self::request_payload( $timestamp, $method, $path, $query, $body ), $secret );
		return hash_equals( $expected, strtolower( trim( $signature ) ) );
	}

	/**
	 * The signature header value for a webhook sent at $timestamp (Unix seconds).
	 */
	public static function webhook_header( string $body, string $secret, string $timestamp ): string {
		return 'sha256=' . self::sign( $timestamp . '.' . $body, $secret );
	}
}
