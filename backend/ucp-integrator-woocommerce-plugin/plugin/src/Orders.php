<?php
/**
 * Orders.
 *
 * @package UcpIntegrator\Connector
 */

namespace UcpIntegrator\Connector;

use Automattic\WooCommerce\StoreApi\Exceptions\RouteException;
use Automattic\WooCommerce\StoreApi\Utilities\CartTokenUtils;
use Automattic\WooCommerce\StoreApi\Utilities\OrderController;
use Automattic\WooCommerce\Checkout\Helpers\ReserveStockException;
use Throwable;
use WC_Order;
use WP_Error;
use WP_REST_Request;
use WP_REST_Response;

/**
 * Places orders from Store API carts and reports on the orders the integrator placed.
 */
final class Orders {

	public const CREATED_VIA = 'ucp-integrator';

	/** Session key remembering the order placed from the cart, so a retried placement returns the same order. */
	private const PLACED_SESSION_KEY = 'ucp_integrator_placed_order';

	/**
	 * Statuses an unpaid order can be cancelled from. "processing" is included for cash on delivery, which WooCommerce
	 * moves to processing before any money is collected; a paid processing order is refused.
	 */
	private const CANCELLABLE = array( 'pending', 'on-hold', 'failed', 'checkout-draft', 'processing' );

	/**
	 * An agent may send a delivery address without a recipient's name (UCP destinations have none). WooCommerce
	 * requires one, so the buyer's name from the billing address stands in: the buyer receives the parcel.
	 */
	private static function name_the_recipient(): void {
		$customer = WC()->customer;
		if ( null === $customer || ! WC()->cart->needs_shipping() ) {
			return;
		}

		if ( '' === trim( $customer->get_shipping_first_name() . $customer->get_shipping_last_name() ) ) {
			$customer->set_shipping_first_name( $customer->get_billing_first_name() );
			$customer->set_shipping_last_name( $customer->get_billing_last_name() );
			$customer->save();
		}
	}

	/**
	 * POST /orders, with the Store API cart's Cart-Token header: turns the cart into a pending order and holds its
	 * stock until it is paid or cancelled (ADR-0005). The cart is left as it is.
	 *
	 * @return WP_REST_Response|WP_Error
	 */
	public static function place_from_cart( WP_REST_Request $request ) {
		$token = (string) $request->get_header( 'cart_token' );
		if ( '' === $token || ! CartTokenUtils::validate_cart_token( $token ) ) {
			return RestApi::error( 'cart_not_found', 'The cart token is missing, invalid or expired.', 404 );
		}

		wc_load_cart();
		$cart = WC()->cart;
		if ( null === $cart || $cart->is_empty() ) {
			return RestApi::error( 'cart_empty', 'The cart is empty.', 409 );
		}

		$cart->calculate_totals();
		$existing = self::already_placed( $cart->get_cart_hash() );
		if ( null !== $existing ) {
			return new WP_REST_Response( OrderView::of( $existing ), 200 );
		}

		self::name_the_recipient();
		$controller = new OrderController();
		$order      = null;
		try {
			$order = $controller->create_order_from_cart();
			$controller->validate_order_before_payment( $order );
			$order->set_created_via( self::CREATED_VIA );
			// The cart's last-chosen gateway is not a payment choice: the integrator pays separately.
			$order->set_payment_method( '' );
			$order->update_meta_data( '_ucp_integrator_cart_hash', $cart->get_cart_hash() );
			StoreApiExtension::copy_extras_to_order( $order );
			$order->set_status( 'pending', __( 'Placed by an AI shopping agent through the UCP Integrator.', 'ucp-integrator-connector' ) );
			$order->save();
			wc_reserve_stock_for_order( $order );
		} catch ( ReserveStockException $e ) {
			self::discard( $order );
			return RestApi::error( 'out_of_stock', $e->getMessage(), 409 );
		} catch ( RouteException $e ) {
			self::discard( $order );
			return RestApi::error( self::route_error_code( $e->getErrorCode() ), wp_strip_all_tags( $e->getMessage() ), $e->getCode() >= 400 ? $e->getCode() : 400 );
		} catch ( Throwable $e ) {
			self::discard( $order );
			wc_get_logger()->error( 'Order placement failed: ' . $e->getMessage(), array( 'source' => 'ucp-integrator' ) );
			return RestApi::error( 'placement_failed', 'The order could not be placed.', 500 );
		}

		WC()->session->set(
			self::PLACED_SESSION_KEY,
			array(
				'order_id'  => $order->get_id(),
				'cart_hash' => $cart->get_cart_hash(),
			)
		);

		return new WP_REST_Response( OrderView::of( $order ), 201 );
	}

	/**
	 * GET /orders/{id}.
	 *
	 * @return WP_REST_Response|WP_Error
	 */
	public static function get( WP_REST_Request $request ) {
		$order = self::find( (int) $request['id'] );
		return $order instanceof WC_Order ? new WP_REST_Response( OrderView::of( $order ) ) : $order;
	}

	/**
	 * POST /orders/{id}/cancel: cancels an unpaid order and releases its stock. Cancelling a cancelled order is a
	 * no-op; a paid one can't be cancelled here (that is a refund, done in the shop).
	 *
	 * @return WP_REST_Response|WP_Error
	 */
	public static function cancel( WP_REST_Request $request ) {
		$order = self::find( (int) $request['id'] );
		if ( ! $order instanceof WC_Order ) {
			return $order;
		}

		if ( 'cancelled' === $order->get_status() ) {
			return new WP_REST_Response( OrderView::of( $order ) );
		}

		if ( OrderView::paid( $order ) || ! in_array( $order->get_status(), self::CANCELLABLE, true ) ) {
			return RestApi::error( 'not_cancellable', sprintf( 'An order that is %s cannot be cancelled.', $order->get_status() ), 409 );
		}

		$order->update_status( 'cancelled', __( 'Cancelled through the UCP Integrator.', 'ucp-integrator-connector' ) );
		wc_release_stock_for_order( $order );

		return new WP_REST_Response( OrderView::of( wc_get_order( $order->get_id() ) ) );
	}

	/**
	 * GET /orders?customer={id}&page={n}&per_page={n}: a customer's orders, newest first.
	 *
	 * @return WP_REST_Response|WP_Error
	 */
	public static function list_for_customer( WP_REST_Request $request ) {
		$customer = (int) $request->get_param( 'customer' );
		if ( $customer <= 0 || ! get_userdata( $customer ) ) {
			return RestApi::error( 'customer_not_found', 'No such customer.', 404 );
		}

		$page     = max( 1, (int) ( $request->get_param( 'page' ) ?? 1 ) );
		$per_page = min( 100, max( 1, (int) ( $request->get_param( 'per_page' ) ?? 20 ) ) );
		$result   = wc_get_orders(
			array(
				'customer_id' => $customer,
				'type'        => 'shop_order',
				'status'      => array_diff( array_keys( wc_get_order_statuses() ), array( 'wc-checkout-draft' ) ),
				'orderby'     => 'date',
				'order'       => 'DESC',
				'limit'       => $per_page,
				'page'        => $page,
				'paginate'    => true,
			)
		);

		return new WP_REST_Response(
			array(
				'orders'    => array_map( array( OrderView::class, 'of' ), $result->orders ),
				'next_page' => $page < (int) $result->max_num_pages ? (string) ( $page + 1 ) : null,
			)
		);
	}

	/**
	 * GET /orders/changes?since={cursor}&limit={n}: the integrator's orders modified at or after the cursor, oldest
	 * first. Placed orders only; nothing else in the shop is visible here.
	 *
	 * @return WP_REST_Response
	 */
	public static function changes( WP_REST_Request $request ) {
		$now                    = time();
		list( $since, $after )  = ChangeCursor::start( $request->get_param( 'since' ), $now );
		$limit                  = min( 100, max( 1, (int) ( $request->get_param( 'limit' ) ?? 50 ) ) );
		$base                   = array(
			'type'        => 'shop_order',
			'created_via' => self::CREATED_VIA,
			'status'      => array_diff( array_keys( wc_get_order_statuses() ), array( 'wc-checkout-draft' ) ),
		);

		// The rest of the cursor's second: ids above the last one returned. Few orders share a second, so all ids are read.
		$tied = array_map( 'intval', wc_get_orders( $base + array( 'date_modified' => $since . '...' . $since, 'return' => 'ids', 'limit' => -1 ) ) );
		$tied = array_values( array_filter( $tied, static fn( int $id ) => $id > $after ) );
		sort( $tied );
		$orders = array_values( array_filter( array_map( 'wc_get_order', array_slice( $tied, 0, $limit ) ) ) );

		if ( count( $orders ) < $limit ) {
			$later  = wc_get_orders(
				$base + array(
					'date_modified' => '>=' . ( $since + 1 ),
					'orderby'       => array(
						'modified' => 'ASC',
						'ID'       => 'ASC',
					),
					'limit'         => $limit - count( $orders ),
				)
			);
			$orders = array_merge( $orders, $later );
		}

		$seen    = array();
		$changes = array();
		foreach ( $orders as $order ) {
			$at        = $order->get_date_modified();
			$seen[]    = array( $at ? $at->getTimestamp() : $since, $order->get_id() );
			$changes[] = array(
				'order_id'   => (string) $order->get_id(),
				'status'     => $order->get_status(),
				'changed_at' => $at ? $at->format( DATE_ATOM ) : gmdate( DATE_ATOM, $since ),
			);
		}

		return new WP_REST_Response(
			array(
				'changes'     => $changes,
				'next_cursor' => ChangeCursor::next( array( $since, $after ), $seen, $now ),
			)
		);
	}

	/**
	 * An order the integrator placed. Others are reported as missing, so the integrator can't read the shop's
	 * other orders through this API.
	 *
	 * @return WC_Order|WP_Error
	 */
	public static function find( int $id ) {
		$order = $id > 0 ? wc_get_order( $id ) : false;
		if ( ! $order instanceof WC_Order || self::CREATED_VIA !== $order->get_created_via() ) {
			return RestApi::error( 'order_not_found', 'No such order.', 404 );
		}

		return $order;
	}

	/**
	 * The order already placed from this cart, while the cart is unchanged and the order still open.
	 */
	private static function already_placed( string $cart_hash ): ?WC_Order {
		$placed = WC()->session->get( self::PLACED_SESSION_KEY );
		if ( ! is_array( $placed ) || ( $placed['cart_hash'] ?? null ) !== $cart_hash ) {
			return null;
		}

		$order = wc_get_order( (int) ( $placed['order_id'] ?? 0 ) );
		return $order instanceof WC_Order && in_array( $order->get_status(), array( 'pending', 'on-hold', 'processing', 'completed' ), true ) ? $order : null;
	}

	/**
	 * Removes a draft that failed validation, so it neither holds stock nor clutters the order list.
	 */
	private static function discard( ?WC_Order $order ): void {
		if ( $order instanceof WC_Order && $order->get_id() > 0 ) {
			wc_release_stock_for_order( $order );
			$order->delete( true );
		}
	}

	/**
	 * Store API validation codes the integrator's mapping distinguishes.
	 */
	private static function route_error_code( string $code ): string {
		return match ( true ) {
			str_contains( $code, 'coupon' )                                     => 'invalid_coupon',
			str_contains( $code, 'stock' )                                      => 'out_of_stock',
			str_contains( $code, 'shipping' ), str_contains( $code, 'address' ) => 'invalid_address',
			str_contains( $code, 'email' )                                      => 'invalid_email',
			default                                                             => 'invalid_order',
		};
	}
}
