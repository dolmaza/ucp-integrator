<?php

namespace UcpIntegrator\Connector\Tests\Unit;

use PHPUnit\Framework\Attributes\DataProvider;
use PHPUnit\Framework\TestCase;
use UcpIntegrator\Connector\Signature;

final class SignatureTest extends TestCase {

	private const SECRET = 'test-secret-0123456789abcdef0123456789';

	public function test_matches_the_integrators_hmac_payload_template(): void {
		// The integrator renders "{{ timestamp }}.{{ method }}.{{ path }}.{{ query }}.{{ body }}" and sends lower-case hex.
		$expected = hash_hmac( 'sha256', '1796500000.POST./wp-json/ucp-integrator/v1/orders/12/pay..{"type":"cashOnDelivery"}', self::SECRET );

		$this->assertTrue( Signature::verify_request( $expected, '1796500000', 'post', '/wp-json/ucp-integrator/v1/orders/12/pay', '', '{"type":"cashOnDelivery"}', self::SECRET, 1796500000 ) );
	}

	public function test_accepts_upper_case_hex_and_surrounding_spaces(): void {
		$signature = Signature::sign( Signature::request_payload( '100', 'GET', '/p', 'a=1', '' ), self::SECRET );

		$this->assertTrue( Signature::verify_request( ' ' . strtoupper( $signature ) . ' ', '100', 'GET', '/p', 'a=1', '', self::SECRET, 100 ) );
	}

	#[DataProvider( 'tampered' )]
	public function test_refuses_any_change_to_what_was_signed( string $method, string $path, string $query, string $body ): void {
		$signature = Signature::sign( Signature::request_payload( '100', 'POST', '/orders/1/cancel', '', '{}' ), self::SECRET );

		$this->assertFalse( Signature::verify_request( $signature, '100', $method, $path, $query, $body, self::SECRET, 100 ) );
	}

	public static function tampered(): array {
		return array(
			'method' => array( 'GET', '/orders/1/cancel', '', '{}' ),
			'path'   => array( 'POST', '/orders/2/cancel', '', '{}' ),
			'query'  => array( 'POST', '/orders/1/cancel', 'x=1', '{}' ),
			'body'   => array( 'POST', '/orders/1/cancel', '', '{"a":1}' ),
		);
	}

	public function test_refuses_stale_and_future_timestamps(): void {
		$signature = Signature::sign( Signature::request_payload( '1000', 'GET', '/p', '', '' ), self::SECRET );

		$this->assertTrue( Signature::verify_request( $signature, '1000', 'GET', '/p', '', '', self::SECRET, 1000 + Signature::MAX_SKEW_SECONDS ) );
		$this->assertFalse( Signature::verify_request( $signature, '1000', 'GET', '/p', '', '', self::SECRET, 1001 + Signature::MAX_SKEW_SECONDS ) );
		$this->assertFalse( Signature::verify_request( $signature, '1000', 'GET', '/p', '', '', self::SECRET, 999 - Signature::MAX_SKEW_SECONDS ) );
	}

	public function test_refuses_missing_parts_and_an_empty_secret(): void {
		$signature = Signature::sign( Signature::request_payload( '100', 'GET', '/p', '', '' ), '' );

		$this->assertFalse( Signature::verify_request( null, '100', 'GET', '/p', '', '', self::SECRET, 100 ) );
		$this->assertFalse( Signature::verify_request( $signature, null, 'GET', '/p', '', '', self::SECRET, 100 ) );
		$this->assertFalse( Signature::verify_request( $signature, '1e2', 'GET', '/p', '', '', self::SECRET, 100 ) );
		$this->assertFalse( Signature::verify_request( $signature, '100', 'GET', '/p', '', '', '', 100 ) );
	}

	public function test_webhook_header_is_sha256_hex_of_the_timestamp_and_the_body(): void {
		$this->assertSame(
			'sha256=' . hash_hmac( 'sha256', '1796650000.{"order_id":"7"}', self::SECRET ),
			Signature::webhook_header( '{"order_id":"7"}', self::SECRET, '1796650000' )
		);
		$this->assertNotSame(
			Signature::webhook_header( '{"order_id":"7"}', self::SECRET, '1796650000' ),
			Signature::webhook_header( '{"order_id":"7"}', self::SECRET, '1796650001' )
		);
	}
}
