<?php
/**
 * Phone number matching.
 *
 * @package UcpIntegrator\Connector
 */

namespace UcpIntegrator\Connector;

/**
 * Shops store phones as typed ("555 12 34 56", "+995 555-123-456", "00995555123456"); the integrator asks in E.164.
 */
final class Phone {

	/**
	 * The digits of a stored phone as an international number, or null when it can't be one.
	 *
	 * @param string $stored               The phone as the shop holds it.
	 * @param string $default_country_code Calling code for national numbers, digits only (995 for Georgia).
	 * @param int    $national_length      Length of a national number without trunk prefix (9 in Georgia).
	 */
	public static function to_international_digits( string $stored, string $default_country_code, int $national_length ): ?string {
		$has_plus = str_starts_with( ltrim( $stored ), '+' );
		$digits   = preg_replace( '/\D+/', '', $stored ) ?? '';
		if ( '' === $digits ) {
			return null;
		}

		if ( $has_plus ) {
			return $digits;
		}

		if ( str_starts_with( $digits, '00' ) ) {
			return substr( $digits, 2 );
		}

		$national = ltrim( $digits, '0' );
		if ( strlen( $national ) === $national_length ) {
			return $default_country_code . $national;
		}

		return $digits;
	}

	/**
	 * Whether a stored phone is the given E.164 number.
	 */
	public static function matches( string $stored, string $e164, string $default_country_code = '995', int $national_length = 9 ): bool {
		$wanted = preg_replace( '/\D+/', '', $e164 ) ?? '';
		return '' !== $wanted && self::to_international_digits( $stored, $default_country_code, $national_length ) === $wanted;
	}

	/**
	 * The last digits of a number, to narrow a database search before matching exactly.
	 */
	public static function search_suffix( string $e164, int $length = 7 ): string {
		$digits = preg_replace( '/\D+/', '', $e164 ) ?? '';
		return substr( $digits, -$length );
	}
}
