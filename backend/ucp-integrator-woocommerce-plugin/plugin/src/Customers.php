<?php
/**
 * Customers.
 *
 * @package UcpIntegrator\Connector
 */

namespace UcpIntegrator\Connector;

use WC_Customer;
use WC_Payment_Token_CC;
use WC_Payment_Tokens;
use WP_Error;
use WP_REST_Request;
use WP_REST_Response;
use WP_User_Query;

/**
 * Finds a registered customer by phone for identity linking (ADR-0008), and lists their addresses and saved cards.
 */
final class Customers {

	/** At most this many candidates are compared exactly; a shop with more matches on the suffix is ambiguous anyway. */
	private const MAX_CANDIDATES = 50;

	/**
	 * GET /customers?phone=+995555123456.
	 *
	 * @return WP_REST_Response|WP_Error
	 */
	public static function find_by_phone( WP_REST_Request $request ) {
		$phone = (string) $request->get_param( 'phone' );
		if ( ! preg_match( '/^\+[1-9]\d{6,14}$/', $phone ) ) {
			return RestApi::error( 'invalid_phone', 'The phone must be in E.164 form, e.g. +995555123456.', 422 );
		}

		$query = new WP_User_Query(
			array(
				'number'      => self::MAX_CANDIDATES,
				'fields'      => 'ID',
				'count_total' => false,
				// The billing phone only (security review H2). The shipping phone is the recipient's: anyone who ever had
				// a parcel sent to them would otherwise be offered the sender's account. Neither phone is verified by
				// WooCommerce, which is why the gateway also confirms a first linking by email.
				'meta_query'  => array( // phpcs:ignore WordPress.DB.SlowDBQuery.slow_db_query_meta_query -- bounded, and only on identity linking.
					array(
						'key'     => 'billing_phone',
						'value'   => Phone::search_suffix( $phone ),
						'compare' => 'LIKE',
					),
				),
			)
		);

		$country = self::calling_code();
		$matches = array();
		foreach ( $query->get_results() as $user_id ) {
			$customer = new WC_Customer( (int) $user_id );
			if ( Phone::matches( $customer->get_billing_phone(), $phone, $country ) ) {
				$matches[] = $customer;
			}
		}

		if ( array() === $matches ) {
			return RestApi::error( 'customer_not_found', 'No customer has this phone.', 404 );
		}

		if ( count( $matches ) > 1 ) {
			// Linking an agent to the wrong account is worse than not linking: let the shopper sort it out in the shop.
			return RestApi::error( 'customer_ambiguous', 'More than one customer has this phone.', 409 );
		}

		$customer = $matches[0];
		return new WP_REST_Response(
			array(
				'id'    => (string) $customer->get_id(),
				'phone' => $phone,
				'name'  => trim( $customer->get_first_name() . ' ' . $customer->get_last_name() ),
				'email' => $customer->get_email(),
			)
		);
	}

	/**
	 * GET /customers/{id}/addresses: the shipping and billing addresses on file, shipping first.
	 *
	 * @return WP_REST_Response|WP_Error
	 */
	public static function addresses( WP_REST_Request $request ) {
		$customer = self::customer( (int) $request['id'] );
		if ( ! $customer instanceof WC_Customer ) {
			return $customer;
		}

		$addresses = array();
		foreach ( array( 'shipping', 'billing' ) as $type ) {
			$address = $customer->{"get_{$type}"}();
			if ( '' === ( $address['address_1'] ?? '' ) || '' === ( $address['city'] ?? '' ) ) {
				continue;
			}

			$address['phone']    = $address['phone'] ?? '';
			$address['type']     = $type;
			$address['district'] = (string) $customer->get_meta( "{$type}_district" );
			$address['landmark'] = (string) $customer->get_meta( "{$type}_landmark" );
			$addresses[]         = $address;
		}

		return new WP_REST_Response( array( 'addresses' => self::without_duplicates( $addresses ) ) );
	}

	/**
	 * GET /customers/{id}/payment-tokens: the customer's saved cards, at gateways that are enabled and can charge them.
	 *
	 * @return WP_REST_Response|WP_Error
	 */
	public static function payment_tokens( WP_REST_Request $request ) {
		$customer = self::customer( (int) $request['id'] );
		if ( ! $customer instanceof WC_Customer ) {
			return $customer;
		}

		$gateways = WC()->payment_gateways() ? WC()->payment_gateways()->payment_gateways() : array();
		$tokens   = array();
		foreach ( WC_Payment_Tokens::get_customer_tokens( $customer->get_id() ) as $token ) {
			$gateway = $gateways[ $token->get_gateway_id() ] ?? null;
			if ( null === $gateway || 'yes' !== $gateway->enabled || ! $gateway->supports( 'tokenization' ) ) {
				continue;
			}

			$card     = $token instanceof WC_Payment_Token_CC ? $token : null;
			$tokens[] = array(
				'id'           => (string) $token->get_id(),
				'gateway'      => $token->get_gateway_id(),
				'brand'        => $card ? $card->get_card_type() : null,
				'last4'        => $card ? $card->get_last4() : null,
				'expiry_month' => $card ? (int) $card->get_expiry_month() : null,
				'expiry_year'  => $card ? (int) $card->get_expiry_year() : null,
				'is_default'   => $token->is_default(),
			);
		}

		return new WP_REST_Response( array( 'tokens' => $tokens ) );
	}

	/**
	 * A registered customer, or a 404.
	 *
	 * @return WC_Customer|WP_Error
	 */
	private static function customer( int $id ) {
		if ( $id <= 0 || ! get_userdata( $id ) ) {
			return RestApi::error( 'customer_not_found', 'No such customer.', 404 );
		}

		return new WC_Customer( $id );
	}

	/**
	 * Billing often repeats shipping.
	 *
	 * @param array<int,array<string,string>> $addresses Addresses.
	 * @return array<int,array<string,string>>
	 */
	private static function without_duplicates( array $addresses ): array {
		$seen = array();
		$kept = array();
		foreach ( $addresses as $address ) {
			$key = strtolower( implode( '|', array( $address['address_1'], $address['address_2'] ?? '', $address['city'], $address['country'] ?? '' ) ) );
			if ( ! isset( $seen[ $key ] ) ) {
				$seen[ $key ] = true;
				$kept[]       = $address;
			}
		}

		return $kept;
	}

	/**
	 * The shop country's calling code, for phones stored without one.
	 */
	private static function calling_code(): string {
		$code = WC()->countries ? WC()->countries->get_country_calling_code( WC()->countries->get_base_country() ) : '';
		$code = is_array( $code ) ? (string) reset( $code ) : (string) $code;
		$code = preg_replace( '/\D+/', '', $code );
		return '' !== $code ? $code : '995';
	}
}
