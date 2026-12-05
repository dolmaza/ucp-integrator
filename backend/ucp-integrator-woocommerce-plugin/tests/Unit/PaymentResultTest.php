<?php

namespace UcpIntegrator\Connector\Tests\Unit;

use PHPUnit\Framework\TestCase;
use UcpIntegrator\Connector\PaymentResult;

final class PaymentResultTest extends TestCase {

	private const THANK_YOU = 'https://shop.example/checkout/order-received/7/?key=wc_order_x';

	public function test_a_paid_order_is_paid_whatever_the_gateway_said(): void {
		$this->assertSame( 'paid', PaymentResult::interpret( null, true, 'processing', self::THANK_YOU, null )['status'] );
	}

	public function test_a_redirect_elsewhere_is_a_payment_page(): void {
		$result = PaymentResult::interpret( array( 'result' => 'success', 'redirect' => 'https://bank.example/pay?id=1' ), false, 'pending', self::THANK_YOU, null );

		$this->assertSame( array( 'status' => 'redirect', 'redirect_url' => 'https://bank.example/pay?id=1', 'message' => null ), $result );
	}

	public function test_success_to_the_thank_you_page_without_payment_is_deferred(): void {
		// Cash on delivery: WooCommerce moves the order to processing and shows the thank-you page; no money yet.
		$result = PaymentResult::interpret( array( 'result' => 'success', 'redirect' => self::THANK_YOU . '&utm=1' ), false, 'processing', self::THANK_YOU, null );

		$this->assertSame( 'deferred', $result['status'] );
	}

	public function test_on_hold_is_deferred(): void {
		$this->assertSame( 'deferred', PaymentResult::interpret( array( 'result' => 'success', 'redirect' => 'https://elsewhere.example' ), false, 'on-hold', self::THANK_YOU, null )['status'] );
	}

	public function test_failure_carries_the_gateways_notice(): void {
		$result = PaymentResult::interpret( array( 'result' => 'failure' ), false, 'pending', self::THANK_YOU, 'The card was declined.' );

		$this->assertSame( array( 'status' => 'failed', 'redirect_url' => null, 'message' => 'The card was declined.' ), $result );
	}

	public function test_no_result_without_a_notice_is_a_generic_failure(): void {
		$this->assertSame( 'The payment was not accepted.', PaymentResult::interpret( null, false, 'pending', self::THANK_YOU, null )['message'] );
	}
}
