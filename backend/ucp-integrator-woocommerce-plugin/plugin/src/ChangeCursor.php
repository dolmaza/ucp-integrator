<?php
/**
 * Polling cursor.
 *
 * @package UcpIntegrator\Connector
 */

namespace UcpIntegrator\Connector;

/**
 * The opaque cursor of the order-changes feed: the modification time, in Unix seconds, the next poll starts from.
 * Polls read "modified at or after" the cursor, so an order seen twice is possible and harmless (the integrator reads
 * orders back), while an order is never skipped.
 */
final class ChangeCursor {

	/** How far back the first poll looks. */
	public const FIRST_POLL_LOOKBACK_SECONDS = 86400;

	/**
	 * Where a poll starts.
	 */
	public static function start( ?string $cursor, int $now ): int {
		if ( null !== $cursor && ctype_digit( $cursor ) ) {
			return (int) $cursor;
		}

		return $now - self::FIRST_POLL_LOOKBACK_SECONDS;
	}

	/**
	 * Where the next poll starts.
	 *
	 * @param int        $start    Where this poll started.
	 * @param array<int> $modified Modification times of the orders returned, oldest first.
	 * @param bool       $full     Whether the page was full (more may follow).
	 * @param int        $now      Current Unix time.
	 */
	public static function next( int $start, array $modified, bool $full, int $now ): string {
		if ( array() === $modified ) {
			// Nothing changed: move up to a little before now, so a change being written right now is still caught.
			return (string) max( $start, $now - 5 );
		}

		$last = max( $modified );
		// A full page whose orders all share one second would return the same page forever: step past it.
		return (string) ( $full && $last === $start ? $last + 1 : $last );
	}
}
