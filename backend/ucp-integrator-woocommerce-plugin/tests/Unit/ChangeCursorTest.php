<?php

namespace UcpIntegrator\Connector\Tests\Unit;

use PHPUnit\Framework\TestCase;
use UcpIntegrator\Connector\ChangeCursor;

final class ChangeCursorTest extends TestCase {

	public function test_the_first_poll_looks_back_a_day(): void {
		$this->assertSame( array( 100000 - ChangeCursor::FIRST_POLL_LOOKBACK_SECONDS, 0 ), ChangeCursor::start( null, 100000 ) );
		$this->assertSame( array( 100000 - ChangeCursor::FIRST_POLL_LOOKBACK_SECONDS, 0 ), ChangeCursor::start( 'garbage', 100000 ) );
		$this->assertSame( array( 100000 - ChangeCursor::FIRST_POLL_LOOKBACK_SECONDS, 0 ), ChangeCursor::start( '500:x', 100000 ) );
	}

	public function test_reads_the_second_and_the_last_id(): void {
		$this->assertSame( array( 500, 42 ), ChangeCursor::start( '500:42', 100000 ) );
	}

	public function test_a_bare_second_starts_from_that_whole_second(): void {
		$this->assertSame( array( 500, 0 ), ChangeCursor::start( '500', 100000 ) );
	}

	public function test_moves_to_the_last_change_returned(): void {
		$this->assertSame( '730:9', ChangeCursor::next( array( 500, 0 ), array( array( 600, 12 ), array( 730, 9 ) ), 1000 ) );
	}

	public function test_a_page_inside_one_busy_second_keeps_its_place_in_it(): void {
		// 120 orders modified at second 500, pages of 50: the cursor walks the ids instead of repeating or skipping them.
		$first  = ChangeCursor::next( array( 500, 0 ), array_map( static fn( $id ) => array( 500, $id ), range( 1, 50 ) ), 1000 );
		$second = ChangeCursor::next( ChangeCursor::start( $first, 1000 ), array_map( static fn( $id ) => array( 500, $id ), range( 51, 100 ) ), 1000 );

		$this->assertSame( '500:50', $first );
		$this->assertSame( '500:100', $second );
	}

	public function test_an_empty_page_moves_to_just_before_now(): void {
		$this->assertSame( '995:0', ChangeCursor::next( array( 500, 7 ), array(), 1000 ) );
		$this->assertSame( '999:7', ChangeCursor::next( array( 999, 7 ), array(), 1000 ) );
	}
}
