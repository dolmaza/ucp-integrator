<?php
/**
 * Polling cursor.
 *
 * @package UcpIntegrator\Connector
 */

namespace UcpIntegrator\Connector;

/**
 * The opaque cursor of the order-changes feed: "{seconds}:{order id}", the last change returned. The next poll returns
 * the orders modified in that same second with a higher id, then those modified later, oldest first and by id within
 * a second. Any number of orders sharing one second are paged through without repeats or gaps. An order modified
 * again moves past the cursor and is reported again, which is harmless (the integrator reads orders back).
 */
final class ChangeCursor {

	/** How far back the first poll looks. */
	public const FIRST_POLL_LOOKBACK_SECONDS = 86400;

	/** How far behind now an empty poll moves the cursor, so a change being written right now is still caught. */
	public const SETTLE_SECONDS = 5;

	/**
	 * Where a poll starts: the second, and the highest order id of that second already returned.
	 * A bare number (the first cursor format) means "from that second on".
	 *
	 * @return array{0:int,1:int}
	 */
	public static function start( ?string $cursor, int $now ): array {
		if ( null !== $cursor && 1 === preg_match( '/^(\d{1,12})(?::(\d{1,20}))?$/', $cursor, $parts ) ) {
			return array( (int) $parts[1], isset( $parts[2] ) ? (int) $parts[2] : 0 );
		}

		return array( $now - self::FIRST_POLL_LOOKBACK_SECONDS, 0 );
	}

	/**
	 * Where the next poll starts.
	 *
	 * @param array{0:int,1:int}       $start Where this poll started.
	 * @param array<array{0:int,1:int}> $seen  The orders returned as [modified seconds, id], in feed order.
	 * @param int                      $now   Current Unix time.
	 */
	public static function next( array $start, array $seen, int $now ): string {
		if ( array() !== $seen ) {
			$last = $seen[ count( $seen ) - 1 ];
			return $last[0] . ':' . $last[1];
		}

		$settled = $now - self::SETTLE_SECONDS;
		return $settled > $start[0] ? $settled . ':0' : $start[0] . ':' . $start[1];
	}
}
