<?php

namespace UcpIntegrator\Connector\Tests\Unit;

use PHPUnit\Framework\Attributes\DataProvider;
use PHPUnit\Framework\TestCase;
use UcpIntegrator\Connector\Phone;

final class PhoneTest extends TestCase {

	#[DataProvider( 'same_number' )]
	public function test_matches_the_ways_shops_store_a_georgian_mobile( string $stored ): void {
		$this->assertTrue( Phone::matches( $stored, '+995555123456' ) );
	}

	public static function same_number(): array {
		return array(
			'e164'             => array( '+995555123456' ),
			'spaced'           => array( '+995 555 12 34 56' ),
			'international 00' => array( '00995555123456' ),
			'national'         => array( '555123456' ),
			'national spaced'  => array( '555 12-34-56' ),
			'trunk zero'       => array( '0555123456' ),
		);
	}

	#[DataProvider( 'other_number' )]
	public function test_does_not_match_other_numbers( string $stored ): void {
		$this->assertFalse( Phone::matches( $stored, '+995555123456' ) );
	}

	public static function other_number(): array {
		return array(
			'other mobile'       => array( '+995555123457' ),
			'other country'      => array( '+374555123456' ),
			'suffix only'        => array( '123456' ),
			'empty'              => array( '' ),
			'letters'            => array( 'n/a' ),
		);
	}

	public function test_search_suffix_is_the_last_digits(): void {
		$this->assertSame( '5123456', Phone::search_suffix( '+995555123456' ) );
	}
}
