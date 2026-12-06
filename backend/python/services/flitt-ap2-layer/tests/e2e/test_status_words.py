"""Every status word the mock client prints is one of the words in `web/status.py`
(D3 rows 33 to 44, D4 row 18).

The mock client copies the words (it never imports the layer). The test checks the copy
word for word, runs all eight scenarios, checks every word the client printed for a
payment request, and reads every payment request of the mock agent back: the client's
word must be the layer's word for the same rows. The one planned difference: the agent
door shows no refunded amount, so a partly refunded payment reads "Paid" to the agent.
"""

import re
from collections.abc import Awaitable, Callable
from typing import Any

import pytest
from sqlalchemy import select

from flitt_ap2_layer.context import AppContext
from flitt_ap2_layer.db.schema import payment_requests, payment_tokens, payments
from flitt_ap2_layer.web import status
from mock_client import output
from mock_client.scenarios import SCENARIOS, World, status_word

pytestmark = [pytest.mark.anyio, pytest.mark.integration]

Run = Callable[[str], Awaitable[tuple[int, str]]]
LAYER_WORDS = {s.en for s in status.ALL}


def test_the_mock_clients_words_are_the_layers() -> None:
    assert set(output.STATUS_WORDS) == LAYER_WORDS
    assert len(output.STATUS_WORDS) == len(status.ALL)
    for s in status.ALL:
        assert getattr(output, s.key.upper()) == s.en, s.key


async def test_every_printed_and_read_word_is_a_layer_word(
    scenario: Run, world: tuple[World, Any], layer_ctx: AppContext
) -> None:
    printed: list[str] = []
    for name in SCENARIOS:
        code, out = await scenario(name)
        assert code == 0, out
        printed += re.findall(r"read the payment request: (.+?) \(\d+ ms\)", out)
    assert printed
    assert set(printed) <= LAYER_WORDS, set(printed) - LAYER_WORDS

    w, _ = world
    async with layer_ctx.engines.read.connect() as conn:
        rows = (
            await conn.execute(
                select(
                    payment_requests.c.id,
                    payment_requests.c.state,
                    payment_tokens.c.state.label("token_state"),
                    payments.c.state.label("payment_state"),
                    payments.c.refunded,
                )
                .outerjoin(
                    payment_tokens,
                    payment_tokens.c.payment_request_id == payment_requests.c.id,
                )
                .outerjoin(payments, payments.c.token_id == payment_tokens.c.id)
                .where(payment_requests.c.agent_kid == w.agent.keyid)
            )
        ).all()
    assert len(rows) >= len(SCENARIOS)
    seen: set[str] = set()
    for row in rows:
        word = status_word(await w.agent.read_payment_request(row.id))
        layer = status.status_of(row.state, row.token_state, row.payment_state, row.refunded or 0)
        expected = status.PAID if layer is status.PARTLY_REFUNDED else layer
        assert word == expected.en, (row, word)
        seen.add(word)
    # The scenarios reach most words; a run that shows only one proves little.
    assert {status.PAID.en, status.BLOCKED.en, status.DECLINED.en} <= seen, seen
