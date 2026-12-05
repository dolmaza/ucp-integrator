<?php

namespace UcpIntegrator\Connector\Tests\Unit;

use PHPUnit\Framework\TestCase;
use UcpIntegrator\Connector\Money;

final class MoneyTest extends TestCase {

	public function test_converts_decimal_strings_to_minor_units(): void {
		$this->assertSame( 2450, Money::to_minor( '24.50', 2 ) );
		$this->assertSame( 1999, Money::to_minor( '19.99', 2 ) );
		$this->assertSame( 0, Money::to_minor( '', 2 ) );
		$this->assertSame( 1500, Money::to_minor( 1500, 0 ) );
	}

	public function test_rounds_half_away_from_zero(): void {
		$this->assertSame( 1001, Money::to_minor( '10.005', 2 ) );
		$this->assertSame( 4, Money::to_minor( 0.035, 2 ) );
	}

	public function test_of_builds_the_integrators_money_object(): void {
		$this->assertSame( array( 'amount_minor' => 4550, 'currency' => 'GEL' ), Money::of( '45.50', 'GEL', 2 ) );
	}
}
