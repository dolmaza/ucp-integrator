<?php
/**
 * Order representation.
 *
 * @package UcpIntegrator\Connector
 */

namespace UcpIntegrator\Connector;

use WC_Order;

/**
 * The order as the integrator reads it. The status is WooCommerce's own (without "wc-"): the connector's mapping
 * decides what each means, so a shop's custom statuses ("shipped", "delivered") can be mapped without code.
 */
final class OrderView {

	/**
	 * @return array<string,mixed>
	 */
	public static function of( WC_Order $order ): array {
		$decimals = wc_get_price_decimals();
		$created  = $order->get_date_created();
		$modified = $order->get_date_modified();

		return array(
			'id'             => (string) $order->get_id(),
			'number'         => (string) $order->get_order_number(),
			'status'         => $order->get_status(),
			'paid'           => self::paid( $order ),
			'payment_method' => $order->get_payment_method(),
			'transaction_id' => $order->get_transaction_id() ? $order->get_transaction_id() : null,
			'total'          => Money::of( $order->get_total(), $order->get_currency(), $decimals ),
			'customer_id'    => $order->get_customer_id() ? (string) $order->get_customer_id() : null,
			'created_at'     => $created ? $created->format( DATE_ATOM ) : null,
			'modified_at'    => $modified ? $modified->format( DATE_ATOM ) : null,
			'url'            => $order->get_checkout_order_received_url(),
			'payment_url'    => $order->needs_payment() ? $order->get_checkout_payment_url() : null,
			'shipment'       => self::shipment( $order ),
		);
	}

	/**
	 * Whether money was actually taken. WooCommerce counts "processing" as paid, but cash on delivery is processing
	 * too; only a real payment records the payment date.
	 */
	public static function paid( WC_Order $order ): bool {
		return null !== $order->get_date_paid();
	}

	/**
	 * The latest tracking entry, as the WooCommerce Shipment Tracking extension (and compatible plugins) store it.
	 *
	 * @return array{carrier:?string,tracking_number:?string,tracking_url:?string}|null
	 */
	private static function shipment( WC_Order $order ): ?array {
		$items = $order->get_meta( '_wc_shipment_tracking_items' );
		if ( ! is_array( $items ) || array() === $items ) {
			return null;
		}

		$last = end( $items );
		if ( ! is_array( $last ) ) {
			return null;
		}

		$carrier = $last['custom_tracking_provider'] ?? '';
		$carrier = '' !== $carrier ? $carrier : ( $last['tracking_provider'] ?? '' );

		return array(
			'carrier'         => '' !== $carrier ? (string) $carrier : null,
			'tracking_number' => isset( $last['tracking_number'] ) && '' !== $last['tracking_number'] ? (string) $last['tracking_number'] : null,
			'tracking_url'    => isset( $last['custom_tracking_link'] ) && '' !== $last['custom_tracking_link'] ? (string) $last['custom_tracking_link'] : null,
		);
	}
}
