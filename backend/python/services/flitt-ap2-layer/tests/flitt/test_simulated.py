"""The simulated gateway and the routing of operations by the three mode settings."""

import httpx2
import pytest

from flitt_ap2_layer.flitt import (
    ChargeOutcome,
    FlittClient,
    ReverseOutcome,
    SimulatedFlitt,
    route_gateways,
    simulated_card_order_id,
)

pytestmark = pytest.mark.anyio


async def test_simulated_card_save_gives_a_labelled_card_at_once() -> None:
    sim = SimulatedFlitt()
    order_id = simulated_card_order_id("card-1")
    assert order_id == "sim-card-1"
    order = await sim.create_save_order(order_id)
    assert order.simulated
    assert order.checkout_url is None
    assert order.card is not None
    assert order.card.rectoken.startswith("sim-")
    status = await sim.status(order_id, expected_amount=100)
    assert status.outcome is ChargeOutcome.APPROVED
    assert status.simulated
    assert status.card == order.card


async def test_simulated_charge_approves() -> None:
    sim = SimulatedFlitt()
    result = await sim.recurring(order_id="gaia26-pay-1", amount=1500, rectoken="sim-x")
    assert result.outcome is ChargeOutcome.APPROVED
    assert result.simulated
    assert result.amount == 1500
    assert result.payment_id is not None and result.payment_id.startswith("sim_")
    again = await sim.status("gaia26-pay-1", expected_amount=1500)
    assert again.outcome is ChargeOutcome.APPROVED


async def test_armed_decline_declines_the_next_charge_only() -> None:
    sim = SimulatedFlitt()
    sim.arm_decline()
    assert sim.decline_armed
    first = await sim.recurring(order_id="gaia26-pay-1", amount=1500, rectoken="sim-x")
    second = await sim.recurring(order_id="gaia26-pay-2", amount=1500, rectoken="sim-x")
    assert first.outcome is ChargeOutcome.DECLINED
    assert first.simulated
    assert first.payment_id is None
    assert second.outcome is ChargeOutcome.APPROVED
    assert not sim.decline_armed
    status = await sim.status("gaia26-pay-1")
    assert status.outcome is ChargeOutcome.DECLINED


async def test_simulated_reverse_is_done_and_a_repeat_returns_the_first_answer() -> None:
    sim = SimulatedFlitt()
    await sim.recurring(order_id="gaia26-pay-1", amount=1500, rectoken="sim-x")
    first = await sim.reverse(order_id="gaia26-pay-1", amount=500, reverse_id="rf-1")
    repeat = await sim.reverse(order_id="gaia26-pay-1", amount=500, reverse_id="rf-1")
    assert first.outcome is ReverseOutcome.DONE
    assert first.simulated
    assert repeat == first
    status = await sim.status("gaia26-pay-1")
    assert status.reversal_amount == 500
    assert status.actual_amount == 1000
    await sim.reverse(order_id="gaia26-pay-1", amount=1000, reverse_id="rf-2")
    assert (await sim.status("gaia26-pay-1")).reversal_amount == 1500


async def test_simulated_reverse_of_an_order_it_never_saw_still_succeeds() -> None:
    result = await SimulatedFlitt().reverse(order_id="gaia26-pay-old", amount=5, reverse_id="r")
    assert result.outcome is ReverseOutcome.DONE


async def test_simulated_status_of_an_unknown_order_is_not_found() -> None:
    result = await SimulatedFlitt().status("gaia26-pay-never")
    assert result.outcome is ChargeOutcome.NOT_FOUND
    assert result.simulated


async def test_simulated_status_amount_mismatch_needs_review() -> None:
    sim = SimulatedFlitt()
    await sim.recurring(order_id="gaia26-pay-1", amount=1500, rectoken="sim-x")
    result = await sim.status("gaia26-pay-1", expected_amount=1)
    assert result.outcome is ChargeOutcome.NEEDS_REVIEW


# -- mode routing --------------------------------------------------------------


def real_client() -> FlittClient:
    def refuse(request: httpx2.Request) -> httpx2.Response:
        raise AssertionError("routing tests make no call")

    return FlittClient(
        http=httpx2.AsyncClient(transport=httpx2.MockTransport(refuse)),
        base_url="https://pay.flitt.test",
        merchant_id=1549901,
        secret_key="routing-secret",
        public_base_url="http://localhost:8000",
    )


@pytest.mark.parametrize("card", ["real", "simulated"])
@pytest.mark.parametrize("charge", ["real", "simulated"])
@pytest.mark.parametrize("refund", ["real", "simulated"])
def test_each_operation_goes_to_the_gateway_its_mode_names(
    card: str, charge: str, refund: str
) -> None:
    real, sim = real_client(), SimulatedFlitt()
    routed = route_gateways(
        card_mode=card, charge_mode=charge, refund_mode=refund, real=real, simulated=sim
    )
    expected = {"real": real, "simulated": sim}
    assert routed.card is expected[card]
    assert routed.charge is expected[charge]
    assert routed.refund is expected[refund]
    assert routed.refund_for(payment_simulated=False) is expected[refund]


def test_a_refund_of_a_simulated_payment_is_always_simulated() -> None:
    real, sim = real_client(), SimulatedFlitt()
    routed = route_gateways(
        card_mode="real", charge_mode="real", refund_mode="real", real=real, simulated=sim
    )
    assert routed.refund_for(payment_simulated=True) is sim


@pytest.mark.parametrize("field", ["card_mode", "charge_mode", "refund_mode"])
def test_a_bad_mode_value_is_refused(field: str) -> None:
    modes = {"card_mode": "real", "charge_mode": "real", "refund_mode": "real", field: "Real"}
    with pytest.raises(ValueError, match="must be 'real' or 'simulated'"):
        route_gateways(**modes, real=real_client(), simulated=SimulatedFlitt())
