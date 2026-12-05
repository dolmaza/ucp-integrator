<?php
/**
 * Payment outcome interpretation.
 *
 * @package UcpIntegrator\Connector
 */

namespace UcpIntegrator\Connector;

/**
 * Turns what a WooCommerce gateway did into the integrator's payment outcome: paid, redirect (the shopper must finish
 * on a payment page), deferred (accepted for later collection, as cash on delivery is) or failed.
 */
final class PaymentResult {

	public const PAID     = 'paid';
	public const REDIRECT = 'redirect';
	public const DEFERRED = 'deferred';
	public const FAILED   = 'failed';

	/**
	 * Interprets a gateway's process_payment() result against the order's state afterwards.
	 *
	 * @param array<string,mixed>|null $gateway_result What process_payment returned.
	 * @param bool                     $order_paid     Whether the order now counts as paid.
	 * @param string                   $order_status   The order's status afterwards, without "wc-".
	 * @param string                   $thank_you_url  Where the shop sends a shopper whose payment is done.
	 * @param string|null              $error          The gateway's error notice, if it left one.
	 * @return array{status:string,redirect_url:?string,message:?string}
	 */
	public static function interpret( ?array $gateway_result, bool $order_paid, string $order_status, string $thank_you_url, ?string $error ): array {
		if ( $order_paid ) {
			return self::of( self::PAID );
		}

		if ( ! is_array( $gateway_result ) || 'success' !== ( $gateway_result['result'] ?? null ) ) {
			return self::of( self::FAILED, null, $error ?? 'The payment was not accepted.' );
		}

		if ( 'on-hold' === $order_status ) {
			return self::of( self::DEFERRED );
		}

		$redirect = isset( $gateway_result['redirect'] ) && is_string( $gateway_result['redirect'] ) ? $gateway_result['redirect'] : '';
		if ( '' !== $redirect && ! self::same_page( $redirect, $thank_you_url ) ) {
			return self::of( self::REDIRECT, $redirect );
		}

		// Success without payment or a page to finish on: the gateway collects later (cheque, bank transfer).
		return self::of( self::DEFERRED );
	}

	/**
	 * Whether two URLs name the same page, ignoring query and fragment.
	 */
	private static function same_page( string $a, string $b ): bool {
		$strip = static fn( string $url ): string => rtrim( strtok( strtok( $url, '#' ), '?' ), '/' );
		return '' !== $b && $strip( $a ) === $strip( $b );
	}

	/**
	 * @return array{status:string,redirect_url:?string,message:?string}
	 */
	private static function of( string $status, ?string $redirect_url = null, ?string $message = null ): array {
		return array(
			'status'       => $status,
			'redirect_url' => $redirect_url,
			'message'      => $message,
		);
	}
}
