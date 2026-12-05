<?php

namespace UcpIntegrator\Connector\Tests\Unit;

use PHPUnit\Framework\TestCase;
use UcpIntegrator\Connector\ChangeCursor;

final class ChangeCursorTest extends TestCase {

	public function test_the_first_poll_looks_back_a_day(): void {
		$this->assertSame( 100000 - ChangeCursor::FIRST_POLL_LOOKBACK_SECONDS, ChangeCursor::start( null, 100000 ) );
		$this->assertSame( 100000 - ChangeCursor::FIRST_POLL_LOOKBACK_SECONDS, ChangeCursor::start( 'garbage', 100000 ) );
		$this->assertSame( 500, ChangeCursor::start( '500', 100000 ) );
	}

	public function test_moves_to_the_last_change_seen(): void {
		$this->assertSame( '730', ChangeCursor::next( 500, array( 600, 730 ), false, 1000 ) );
	}

	public function test_a_full_page_of_one_second_steps_past_it(): void {
		$this->assertSame( '501', ChangeCursor::next( 500, array( 500, 500 ), true, 1000 ) );
	}

	public function test_an_empty_page_moves_to_just_before_now(): void {
		$this->assertSame( '995', ChangeCursor::next( 500, array(), false, 1000 ) );
		$this->assertSame( '999', ChangeCursor::next( 999, array(), false, 1000 ) );
	}
}
