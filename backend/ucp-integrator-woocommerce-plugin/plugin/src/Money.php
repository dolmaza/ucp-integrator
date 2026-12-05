<?php
/**
 * Money conversion.
 *
 * @package UcpIntegrator\Connector
 */

namespace UcpIntegrator\Connector;

/**
 * The integrator counts money in minor units (tetri for GEL); WooCommerce keeps decimal strings.
 */
final class Money {

	/**
	 * A decimal amount in minor units, rounded half away from zero.
	 *
	 * @param float|int|string $amount   The decimal amount.
	 * @param int              $decimals The currency's decimals.
	 */
	public static function to_minor( $amount, int $decimals ): int {
		return (int) round( (float) $amount * ( 10 ** $decimals ), 0, PHP_ROUND_HALF_UP );
	}

	/**
	 * The integrator's money object.
	 *
	 * @param float|int|string $amount   The decimal amount.
	 * @param string           $currency ISO 4217 code.
	 * @param int              $decimals The currency's decimals.
	 * @return array{amount_minor:int,currency:string}
	 */
	public static function of( $amount, string $currency, int $decimals ): array {
		return array(
			'amount_minor' => self::to_minor( $amount, $decimals ),
			'currency'     => $currency,
		);
	}
}
