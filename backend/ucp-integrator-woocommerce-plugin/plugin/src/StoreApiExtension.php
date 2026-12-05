<?php
/**
 * Store API extension.
 *
 * @package UcpIntegrator\Connector
 */

namespace UcpIntegrator\Connector;

use Automattic\WooCommerce\StoreApi\Schemas\V1\CartItemSchema;
use Automattic\WooCommerce\StoreApi\Schemas\V1\CartSchema;
use Automattic\WooCommerce\StoreApi\Schemas\V1\ProductSchema;
use WC_Order;
use WC_Product;
use WC_Product_Variation;

/**
 * Adds what the integrator needs to the public Store API responses, under extensions["ucp-integrator"]:
 *
 * - products: each variation's id, title, price, stock and SKU (the Store API lists only ids and attributes);
 * - cart items: the parent product id of a variation (the Store API gives only the variation's id);
 * - cart: the buyer's personal ID or passport number and the shipping address's district and landmark, which
 *   Georgian deliveries rely on and WooCommerce has no fields for. They are set through the Store API's
 *   POST /cart/extensions with namespace "ucp-integrator", kept in the cart session, and copied to the order;
 * - cart: the discount codes as the agent spelled them. WooCommerce lower-cases coupon codes, and an agent expects
 *   back the code it applied ("WELCOME10", not "welcome10"); the connector maps applied coupons through this list.
 *
 * Nothing here is private: product data is public, and the cart data belongs to whoever holds the cart token.
 */
final class StoreApiExtension {

	public const NAMESPACE = 'ucp-integrator';

	private const SESSION_KEY = 'ucp_integrator_extras';

	/** The fields an agent may set, and their length limits. */
	private const EXTRA_FIELDS = array(
		'personal_id' => 32,
		'passport_no' => 32,
		'district'    => 100,
		'landmark'    => 200,
	);

	/** At most this many codes, each at most this long, are remembered. */
	private const MAX_CODES = 25;
	private const MAX_CODE_LENGTH = 100;

	/**
	 * Hooks the extension once WooCommerce's blocks code (the Store API) has loaded.
	 */
	public static function register(): void {
		add_action( 'woocommerce_blocks_loaded', array( self::class, 'extend' ) );
		add_filter( 'rest_pre_dispatch', array( self::class, 'refuse_lost_cart' ), 10, 3 );
	}

	/**
	 * The Store API answers a request with an expired or unknown Cart-Token by starting a new, empty cart. For the
	 * integrator that would silently empty an agent's checkout, so its requests (recognised by the signature header)
	 * get a 404 instead. Storefront requests are untouched. This only ever refuses, so the signature is not checked.
	 *
	 * @param mixed            $result  Response so far.
	 * @param \WP_REST_Server  $server  Server.
	 * @param \WP_REST_Request $request Request.
	 * @return mixed
	 */
	public static function refuse_lost_cart( $result, $server, $request ) {
		if ( null !== $result || ! $request instanceof \WP_REST_Request || ! str_starts_with( $request->get_route(), '/wc/store/' ) ) {
			return $result;
		}

		$token = (string) $request->get_header( 'cart_token' );
		if ( '' === $token || null === $request->get_header( RestApi::SIGNATURE_HEADER ) ) {
			return $result;
		}

		return \Automattic\WooCommerce\StoreApi\Utilities\CartTokenUtils::validate_cart_token( $token )
			? $result
			: RestApi::error( 'cart_not_found', 'The cart token is invalid or expired.', 404 );
	}

	/**
	 * Declares the extension data and the update callback.
	 */
	public static function extend(): void {
		if ( ! function_exists( 'woocommerce_store_api_register_endpoint_data' ) ) {
			return;
		}

		woocommerce_store_api_register_endpoint_data(
			array(
				'endpoint'        => ProductSchema::IDENTIFIER,
				'namespace'       => self::NAMESPACE,
				'data_callback'   => array( self::class, 'product_data' ),
				'schema_callback' => static fn() => array(
					'title'       => array(
						'description' => 'The name as plain text.',
						'type'        => 'string',
						'readonly'    => true,
					),
					'description' => array(
						'description' => 'The short description (or else the description) as plain text.',
						'type'        => array( 'string', 'null' ),
						'readonly'    => true,
					),
					'variations'  => array(
						'description' => 'Variations with their price in minor units.',
						'type'        => array( 'array', 'null' ),
						'readonly'    => true,
					),
				),
				'schema_type'     => ARRAY_A,
			)
		);

		woocommerce_store_api_register_endpoint_data(
			array(
				'endpoint'        => CartItemSchema::IDENTIFIER,
				'namespace'       => self::NAMESPACE,
				'data_callback'   => static fn( array $item ) => array(
					'product_id'   => (string) $item['product_id'],
					'variation_id' => ! empty( $item['variation_id'] ) ? (string) $item['variation_id'] : null,
					'title'        => isset( $item['data'] ) && $item['data'] instanceof WC_Product ? self::plain( $item['data']->get_name() ) : null,
				),
				'schema_callback' => static fn() => array(
					'title'        => array(
						'type'     => array( 'string', 'null' ),
						'readonly' => true,
					),
					'product_id'   => array(
						'type'     => 'string',
						'readonly' => true,
					),
					'variation_id' => array(
						'type'     => array( 'string', 'null' ),
						'readonly' => true,
					),
				),
				'schema_type'     => ARRAY_A,
			)
		);

		woocommerce_store_api_register_endpoint_data(
			array(
				'endpoint'        => CartSchema::IDENTIFIER,
				'namespace'       => self::NAMESPACE,
				'data_callback'   => static fn() => self::extras(),
				'schema_callback' => static fn() => array_map(
					static fn() => array(
						'type'     => array( 'string', 'null' ),
						'readonly' => true,
					),
					self::EXTRA_FIELDS
				) + array(
					'coupon_codes' => array(
						'description' => 'Discount codes as the agent spelled them.',
						'type'        => 'array',
						'items'       => array( 'type' => 'string' ),
						'readonly'    => true,
					),
				),
				'schema_type'     => ARRAY_A,
			)
		);

		if ( function_exists( 'woocommerce_store_api_register_update_callback' ) ) {
			woocommerce_store_api_register_update_callback(
				array(
					'namespace' => self::NAMESPACE,
					'callback'  => array( self::class, 'update_extras' ),
				)
			);
		}
	}

	/**
	 * The variations of a variable product.
	 *
	 * @param WC_Product $product The product.
	 * @return array{variations:?array}
	 */
	public static function product_data( WC_Product $product ): array {
		$description = self::plain( $product->get_short_description() );
		$description = '' !== $description ? $description : self::plain( $product->get_description() );
		$text        = array(
			'title'       => self::plain( $product->get_name() ),
			'description' => '' !== $description ? $description : null,
		);
		if ( ! $product->is_type( 'variable' ) ) {
			return $text + array( 'variations' => null );
		}

		$decimals   = wc_get_price_decimals();
		$currency   = get_woocommerce_currency();
		$variations = array();
		foreach ( $product->get_children() as $child_id ) {
			$variation = wc_get_product( $child_id );
			if ( ! $variation instanceof WC_Product_Variation || 'publish' !== $variation->get_status() ) {
				continue;
			}

			$price        = wc_get_price_to_display( $variation );
			$regular      = wc_get_price_to_display( $variation, array( 'price' => $variation->get_regular_price() ) );
			$variations[] = array(
				'id'             => (string) $variation->get_id(),
				'title'          => self::plain( wc_get_formatted_variation( $variation, true, false, false ) ),
				'sku'            => $variation->get_sku() ? $variation->get_sku() : null,
				'price'          => Money::of( $price, $currency, $decimals ),
				'regular_price'  => $variation->is_on_sale() ? Money::of( $regular, $currency, $decimals ) : null,
				'in_stock'       => $variation->is_in_stock() && $variation->is_purchasable(),
				'stock_quantity' => $variation->managing_stock() ? (int) $variation->get_stock_quantity() : null,
			);
		}

		return $text + array( 'variations' => $variations );
	}

	/**
	 * HTML (with entities, shortcodes and blocks) as one line of plain text.
	 */
	private static function plain( string $html ): string {
		$text = html_entity_decode( wp_strip_all_tags( strip_shortcodes( $html ) ), ENT_QUOTES | ENT_HTML5, 'UTF-8' );
		return trim( (string) preg_replace( '/\s+/u', ' ', $text ) );
	}

	/**
	 * Stores the extra buyer and address fields. Only the fields sent change; an empty string clears one.
	 *
	 * @param array<string,mixed> $data The "data" of POST /cart/extensions.
	 */
	public static function update_extras( array $data ): void {
		if ( null === WC()->session ) {
			return;
		}

		$extras = self::extras();
		foreach ( self::EXTRA_FIELDS as $field => $max ) {
			if ( ! array_key_exists( $field, $data ) ) {
				continue;
			}

			$value            = null === $data[ $field ] ? '' : sanitize_text_field( (string) $data[ $field ] );
			$extras[ $field ] = '' === $value ? null : mb_substr( $value, 0, $max );
		}

		if ( array_key_exists( 'coupon_codes', $data ) ) {
			$codes                  = is_array( $data['coupon_codes'] ) ? $data['coupon_codes'] : array();
			$extras['coupon_codes'] = array_slice(
				array_values( array_filter( array_map( static fn( $code ) => mb_substr( sanitize_text_field( (string) $code ), 0, self::MAX_CODE_LENGTH ), $codes ), static fn( $code ) => '' !== $code ) ),
				0,
				self::MAX_CODES
			);
		}

		WC()->session->set( self::SESSION_KEY, $extras );
	}

	/**
	 * The extra fields stored in the cart session.
	 *
	 * @return array<string,mixed>
	 */
	public static function extras(): array {
		$stored = null !== WC()->session ? WC()->session->get( self::SESSION_KEY, array() ) : array();
		$extras = array();
		foreach ( array_keys( self::EXTRA_FIELDS ) as $field ) {
			$extras[ $field ] = is_array( $stored ) && isset( $stored[ $field ] ) && '' !== $stored[ $field ] ? (string) $stored[ $field ] : null;
		}
		$extras['coupon_codes'] = is_array( $stored ) && isset( $stored['coupon_codes'] ) && is_array( $stored['coupon_codes'] ) ? array_values( $stored['coupon_codes'] ) : array();

		return $extras;
	}

	/**
	 * Copies the extras to the order placed from the cart, where the shop's staff see them.
	 */
	public static function copy_extras_to_order( WC_Order $order ): void {
		$extras = self::extras();
		$meta   = array(
			'personal_id' => '_billing_personal_id',
			'passport_no' => '_billing_passport_no',
			'district'    => '_shipping_district',
			'landmark'    => '_shipping_landmark',
		);
		foreach ( $meta as $field => $key ) {
			if ( null !== $extras[ $field ] ) {
				$order->update_meta_data( $key, $extras[ $field ] );
			}
		}
	}
}
