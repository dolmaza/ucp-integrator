<?php
/**
 * Georgian address rules.
 *
 * @package UcpIntegrator\Connector
 */

namespace UcpIntegrator\Connector;

/**
 * WooCommerce has no address locale for Georgia, so it falls back to requiring a state and a postcode, which
 * Georgian addresses rarely have (there is no state list for GE, and postcodes are seldom used). Orders from agents
 * would then fail on fields the shopper can't sensibly give. When the setting is on (the default), both become
 * optional for GE, for agents and human shoppers alike, unless the shop already defines a GE locale of its own.
 */
final class AddressLocale {

	public const OPTION = 'ucp_integrator_georgian_address_locale';

	/**
	 * Hooks the locale.
	 */
	public static function register(): void {
		add_filter( 'woocommerce_get_country_locale', array( self::class, 'locale' ), 20 );
	}

	/**
	 * Whether the relaxed GE locale applies.
	 */
	public static function enabled(): bool {
		return 'no' !== get_option( self::OPTION, 'yes' );
	}

	/**
	 * Adds the GE locale.
	 *
	 * @param array<string,array> $locales Locales by country.
	 * @return array<string,array>
	 */
	public static function locale( $locales ) {
		if ( ! is_array( $locales ) || isset( $locales['GE'] ) || ! self::enabled() ) {
			return $locales;
		}

		$locales['GE'] = array(
			'state'    => array(
				'required' => false,
				'label'    => __( 'Region', 'ucp-integrator-connector' ),
			),
			'postcode' => array( 'required' => false ),
		);
		return $locales;
	}
}
