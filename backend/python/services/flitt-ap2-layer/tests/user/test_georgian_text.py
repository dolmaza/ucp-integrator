"""Georgian text on the limits and approval pages, and Georgian status words (T29, T29b)
[P10].

On both pages each sentence and label comes as a Georgian block (`lang="ka"`) followed by
its English block (`lang="en"`). The checks read the page's language blocks in order: the
outermost ones alternate ka, en, starting with ka; every Georgian block is in Georgian
script with no Latin words (amounts, GEL, ids and shop names aside); no English block
carries Georgian. Buttons and form fields stay as the mock client and the page tests
expect them.
"""

import json
import re
import uuid
from collections.abc import Awaitable, Callable
from html.parser import HTMLParser
from pathlib import Path
from typing import Any

import httpx2
import pytest
from sqlalchemy import update

from ap2_mandates import keys
from flitt_ap2_layer.api.user import approvals as approvals_route
from flitt_ap2_layer.api.user import limits as limits_route
from flitt_ap2_layer.context import AppContext
from flitt_ap2_layer.db.schema import cards, mandate_sets, payment_requests
from flitt_ap2_layer.registry import shop_registry
from flitt_ap2_layer.services import approvals, limits
from flitt_ap2_layer.web import status

from .home_support import AGENT_KID, Seed

pytestmark = pytest.mark.anyio

SignIn = Callable[..., Awaitable[str]]
GEORGIAN = re.compile("[ა-ჿ]")
# What may stay Latin inside a Georgian block: amounts with GEL, the agent code, the shop.
ALLOWED_LATIN = re.compile(rf"\d+\.\d\d GEL|{AGENT_KID[:8]}|Shop A|GEL")


class _LangBlocks(HTMLParser):
    """The outermost elements with a `lang` attribute inside `<main>`, with their text."""

    VOID = frozenset({"input", "br", "meta", "link", "img", "hr"})

    def __init__(self) -> None:
        super().__init__(convert_charrefs=True)
        self.blocks: list[tuple[str, str]] = []
        self.forms: list[dict[str, Any]] = []
        self._in_main = False
        self._stack: list[str] = []
        self._depth_at_block: int | None = None
        self._text: list[str] = []
        self._button: dict[str, Any] | None = None

    def handle_starttag(self, tag: str, attrs: list[tuple[str, str | None]]) -> None:
        a = {k: v or "" for k, v in attrs}
        if tag == "main":
            self._in_main = True
        if not self._in_main:
            return
        if tag == "form":
            self.forms.append({"fields": {}, "buttons": []})
        elif tag == "input" and self.forms:
            self.forms[-1]["fields"][a.get("name")] = a.get("type")
        elif tag == "button" and self.forms:
            self._button = {"name": a.get("name"), "value": a.get("value"), "text": ""}
            self.forms[-1]["buttons"].append(self._button)
        if tag in self.VOID:
            return
        self._stack.append(tag)
        if "lang" in a and self._depth_at_block is None:
            self._depth_at_block = len(self._stack)
            self.blocks.append((a["lang"], ""))
            self._text = []

    def handle_endtag(self, tag: str) -> None:
        if tag == "main":
            self._in_main = False
        if not self._in_main or tag in self.VOID or not self._stack:
            return
        if tag == "button":
            self._button = None
        if self._depth_at_block == len(self._stack):
            lang, _ = self.blocks[-1]
            self.blocks[-1] = (lang, " ".join("".join(self._text).split()))
            self._depth_at_block = None
        self._stack.pop()

    def handle_data(self, data: str) -> None:
        if self._depth_at_block is not None:
            self._text.append(data)
        if self._button is not None:
            self._button["text"] += data.strip()


def parse(html: str) -> _LangBlocks:
    parser = _LangBlocks()
    parser.feed(html)
    return parser


def assert_two_languages(html: str) -> list[tuple[str, str]]:
    """Georgian first, then English, for every pair; Georgian script in ka, none in en."""
    blocks = parse(html).blocks
    assert blocks, "no language blocks"
    langs = [lang for lang, _ in blocks]
    assert langs == ["ka", "en"] * (len(blocks) // 2), langs
    for lang, text in blocks:
        if lang == "ka":
            assert GEORGIAN.search(text), f"no Georgian in {text!r}"
            rest = ALLOWED_LATIN.sub("", text)
            assert not re.search("[A-Za-z]", rest), f"Latin text in a Georgian block: {text!r}"
        else:
            assert not GEORGIAN.search(text), f"Georgian in an English block: {text!r}"
    return blocks


def ka_text(html: str) -> str:
    return " | ".join(text for lang, text in parse(html).blocks if lang == "ka")


# Status words.


def test_every_status_word_has_a_georgian_form() -> None:
    for word in status.ALL:
        ka = word.word("ka")
        assert ka == status.GEORGIAN[word.key]
        assert GEORGIAN.search(ka) and not re.search("[A-Za-z]", ka), (word.key, ka)
    assert set(status.GEORGIAN) == {word.key for word in status.ALL}
    assert len(set(status.GEORGIAN.values())) == len(status.ALL)
    assert status.PAID.word() == "Paid"  # English unchanged


# The limits page.

FULL_LIMITS: dict[str, Any] = {
    "amount_min": None,
    "budget_max": None,
    "line_items": [],
    "valid_days": 7,
}


async def make_proposal(seed: Seed, state: str = "proposed", **limits: Any) -> str:
    return await seed.proposal(state=state, **(FULL_LIMITS | limits))


async def limits_page(
    ctx: AppContext, client: httpx2.AsyncClient, sign_in: SignIn, *, card: bool = True, **kw: Any
) -> tuple[str, str]:
    seed = Seed(ctx)
    if card:
        await seed.card()
    state = kw.pop("state", "proposed")
    proposal_id = await make_proposal(seed, state, **kw)
    await sign_in(client)
    answer = await client.get(f"/limits/{proposal_id}")
    assert answer.status_code == 200
    return proposal_id, answer.text


async def test_limits_proposed_georgian_first(
    ctx: AppContext, client: httpx2.AsyncClient, sign_in: SignIn
) -> None:
    _, html = await limits_page(ctx, client, sign_in, budget_max=20000, amount_min=500)
    blocks = assert_two_languages(html)
    assert blocks[0] == ("ka", "თქვენი აგენტის ლიმიტები")
    assert blocks[1] == ("en", "Limits for your agent")
    ka = ka_text(html)
    assert (
        f"ნება დართეთ აგენტს (კოდი {AGENT_KID[:8]}…), რომ თქვენი დასტურის გარეშე დახარჯოს "
        "ერთ შენაძენზე არაუმეტეს 100.00 GEL და ჯამში არაუმეტეს 200.00 GEL." in ka
    )
    assert "მოქმედებს 13 დეკ. 2026, 14:15-მდე." in ka
    assert "ერთი შენაძენი მინიმუმ 5.00 GEL" in ka
    assert "დარწმუნდით, რომ აგენტი ჩატში იმავე კოდს გაჩვენებთ:" in ka
    # The Georgian sentence comes before its English one in the page source.
    assert html.index("ნება დართეთ აგენტს") < html.index("Allow agent key")
    assert '<p class="lead en" lang="en">' in html


async def test_limits_without_budget_with_items_and_note(
    ctx: AppContext, client: httpx2.AsyncClient, sign_in: SignIn
) -> None:
    seed = Seed(ctx)
    await seed.card()
    proposal_id = await make_proposal(
        seed,
        line_items=[
            {"id": "l1", "quantity": 2, "acceptable_items": [{"id": "m", "title": "Milk"}]}
        ],
    )
    async with ctx.engines.write.begin() as conn:
        from flitt_ap2_layer.db.schema import proposals

        await conn.execute(
            update(proposals).where(proposals.c.id == proposal_id).values(note="Weekly")
        )
    await sign_in(client)
    html = (await client.get(f"/limits/{proposal_id}")).text
    assert_two_languages(html)
    ka = ka_text(html)
    assert "ჯამური ლიმიტი არ არის." in ka
    assert ka.count("აგენტის ტექსტი, არ არის გადამოწმებული") == 2
    assert "2 &times; Milk" in html


async def test_limits_without_card(
    ctx: AppContext, client: httpx2.AsyncClient, sign_in: SignIn
) -> None:
    proposal_id, html = await limits_page(ctx, client, sign_in, card=False)
    assert_two_languages(html)
    assert "ჯერ შეინახეთ ბარათი." in ka_text(html)
    assert 'value="allow" disabled>' in html
    assert f'href="/card?next=%2Flimits%2F{proposal_id}"' in html


@pytest.mark.parametrize(
    ("state", "ka_line"),
    [
        ("confirmed", "დადასტურებულია თქვენ ეს ლიმიტები დაადასტურეთ"),
        ("refused", "უარყოფილია თქვენ უარი თქვით ამ ლიმიტებზე"),
        ("expired", "ვადაგასულია ამ მოთხოვნას ვადა გაუვიდა"),
    ],
)
async def test_limits_decided_states(
    ctx: AppContext,
    client: httpx2.AsyncClient,
    sign_in: SignIn,
    clock: Any,
    state: str,
    ka_line: str,
) -> None:
    seed = Seed(ctx)
    await seed.card()
    proposal_id = await make_proposal(seed, "proposed" if state == "expired" else state)
    if state == "expired":
        clock.advance(1800)
    await sign_in(client)
    html = (await client.get(f"/limits/{proposal_id}")).text
    assert f'id="limits-{state}"' in html
    assert_two_languages(html)
    assert ka_line in ka_text(html)


async def test_limits_buttons_and_fields_unchanged(
    ctx: AppContext, client: httpx2.AsyncClient, sign_in: SignIn
) -> None:
    _, html = await limits_page(ctx, client, sign_in)
    forms = parse(html).forms
    assert len(forms) == 1
    assert forms[0]["fields"] == {"csrf_token": "hidden"}
    assert forms[0]["buttons"] == [
        {"name": "decision", "value": "allow", "text": "Allow these limits"},
        {"name": "decision", "value": "refuse", "text": "Refuse"},
    ]
    assert 'value="allow">Allow these limits</button>' in html
    ka = ka_text(html)
    assert "ვეთანხმები ამ ლიმიტებს" in ka and "უარს ვამბობ" in ka
    assert ka.index("ვეთანხმები ამ ლიმიტებს") < ka.index("უარს ვამბობ")
    assert html.index("ვეთანხმები ამ ლიმიტებს") < html.index("Allow these limits</button>")


# The approval page.

ALL_BROKEN = [
    {"rule": "payment.amount_range", "limit": 10000, "requested": 15000},
    {"rule": "payment.amount_range", "limit": 20000, "requested": 15000},
    {"rule": "payment.budget", "limit": 20000, "requested": 15000, "remaining": 7000},
    {"rule": "payment.agent_recurrence", "limit": 3, "requested": 4},
    {"rule": "payment.amount_range", "limit": "GEL", "requested": "USD"},
    {"rule": "payment.unknown", "limit": 1, "requested": 2},
]
ALL_BROKEN_KA = [
    "შენაძენის თანხა (150.00 GEL) აღემატება ერთი შენაძენის მაქსიმალურ თანხას (100.00 GEL).",
    "შენაძენის თანხა (150.00 GEL) ნაკლებია ერთი შენაძენის მინიმალურ თანხაზე (200.00 GEL).",
    "შენაძენის თანხა (150.00 GEL) აღემატება ბიუჯეტის ნაშთს (70.00 GEL). "
    "ჯამური ბიუჯეტი: 200.00 GEL, გადაჭარბება: 80.00 GEL.",
    "ეს იქნებოდა ამ პერიოდის შენაძენი ნომერი 4. თქვენი ლიმიტია 3.",
    "შენაძენის ვალუტაა USD, თქვენი ლიმიტების ვალუტა კი GEL.",
    "ეს შენაძენი თქვენს ლიმიტს არღვევს.",
]


async def make_pending(ctx: AppContext, broken: list[dict[str, Any]], **options: Any) -> str:
    seed = Seed(ctx)
    card_id = await seed.card()
    set_id = await seed.mandate_set(**options)
    request_id = await seed.request(set_id, "pending_approval", total=15000)
    async with ctx.engines.write.begin() as conn:
        await conn.execute(
            update(payment_requests)
            .where(payment_requests.c.id == request_id)
            .values(broken_limits=json.dumps(broken))
        )
    CARDS[request_id] = card_id
    return request_id


CARDS: dict[str, str] = {}  # request id -> the card saved with it


async def test_approval_pending_georgian_first_with_every_broken_limit(
    ctx: AppContext, client: httpx2.AsyncClient, sign_in: SignIn
) -> None:
    request_id = await make_pending(ctx, ALL_BROKEN)
    await sign_in(client)
    html = (await client.get(f"/approvals/{request_id}")).text
    # USD is a currency code, allowed in its Georgian sentence like GEL.
    blocks = parse(html).blocks
    assert blocks[0][0] == "ka" and blocks[1] == ("en", "Approve one purchase over your limits?")
    assert_two_languages(html.replace("USD", "GEL"))
    ka = ka_text(html)
    for sentence in ALL_BROKEN_KA:
        assert sentence in ka, sentence
    assert "ელოდება თქვენს დადასტურებას" in ka
    assert "ბიუჯეტის ნაშთი ახლა: 200.00 GEL, ჯამური ბიუჯეტიდან 200.00 GEL" in ka
    assert "დადასტურება მხოლოდ ამ შენაძენზე ვრცელდება. თქვენი ლიმიტები არ იცვლება." in ka
    assert "უპასუხეთ 6 დეკ. 2026, 14:30-მდე." in ka
    assert f"მოითხოვა აგენტმა (კოდი {AGENT_KID[:8]}…)" in ka
    # Each Georgian broken-limit sentence sits right before its English one.
    pairs = [b for b in blocks if b[1] in ALL_BROKEN_KA or b[1].startswith(("This ", "A limit"))]
    assert [lang for lang, _ in pairs] == ["ka", "en"] * len(ALL_BROKEN)


async def test_approval_no_budget_and_blockers(
    ctx: AppContext, client: httpx2.AsyncClient, sign_in: SignIn
) -> None:
    request_id = await make_pending(
        ctx, [{"rule": "payment.amount_range", "limit": 10000, "requested": 15000}], budget_max=None
    )
    async with ctx.engines.write.begin() as conn:
        await conn.execute(update(cards).values(state="expired"))
    await sign_in(client)
    html = (await client.get(f"/approvals/{request_id}")).text
    assert_two_languages(html)
    ka = ka_text(html)
    assert "ჯამური ლიმიტი არ არის." in ka
    blockers = re.search(r'<div id="blockers"[^>]*>(.*?)</div>', html, re.S)
    assert blockers is not None
    assert "ბარათი შენახული არ არის. შეინახეთ ბარათი და შემდეგ დაადასტურეთ." in blockers.group(1)
    assert "No card is saved." in blockers.group(1)


async def test_approval_buttons_and_fields_unchanged(
    ctx: AppContext, client: httpx2.AsyncClient, sign_in: SignIn
) -> None:
    request_id = await make_pending(ctx, ALL_BROKEN[:1])
    await sign_in(client)
    html = (await client.get(f"/approvals/{request_id}")).text
    forms = parse(html).forms
    assert len(forms) == 1
    assert forms[0]["fields"] == {"csrf_token": "hidden"}
    assert forms[0]["buttons"] == [
        {"name": "decision", "value": "approve", "text": "Approve this one purchase"},
        {"name": "decision", "value": "refuse", "text": "Refuse"},
    ]
    assert html.index("ვადასტურებ ამ ერთ შენაძენს") < html.index("Approve this one purchase<")


async def set_request(ctx: AppContext, request_id: str, **values: Any) -> None:
    async with ctx.engines.write.begin() as conn:
        await conn.execute(
            update(payment_requests).where(payment_requests.c.id == request_id).values(**values)
        )


@pytest.mark.parametrize(
    ("state", "ka_line"),
    [
        ("approved", "ახლა: დადასტურებულია, ჯერ არ არის გადახდილი."),
        ("refused", "თქვენ ამ შენაძენზე უარი თქვით"),
        ("withdrawn", "აგენტმა ეს მოთხოვნა გააუქმა"),
        ("expired", "დადასტურების ვადა ამოიწურა"),
    ],
)
async def test_approval_decided_states(
    ctx: AppContext,
    client: httpx2.AsyncClient,
    sign_in: SignIn,
    clock: Any,
    state: str,
    ka_line: str,
) -> None:
    request_id = await make_pending(ctx, ALL_BROKEN[:1])
    now = clock()
    if state == "approved":
        await set_request(ctx, request_id, state="approved", decided_at=now)
        await Seed(ctx).token(request_id, CARDS[request_id], "issued", amount=15000)
    elif state == "refused":
        await set_request(ctx, request_id, state="refused", live=0, decided_at=now)
    elif state == "withdrawn":
        await set_request(ctx, request_id, state="refused", live=0, message="released_by_agent")
    else:
        clock.advance(901)
    await sign_in(client)
    html = (await client.get(f"/approvals/{request_id}")).text
    assert f'id="approval-{state}"' in html
    assert_two_languages(html)
    assert ka_line in ka_text(html)
    # The Georgian stamp is not uppercased by style.
    assert '<span lang="ka"><span class="stamp' in html


# T29b: the broken-limit and blocker sentences come in both languages from the service,
# and the flash lines of the limits and approval routes are in both languages.

ALL_BROKEN_EN = [
    "This purchase is 150.00 GEL, over your limit of 100.00 GEL per purchase.",
    "This purchase is 150.00 GEL, under your minimum of 200.00 GEL per purchase.",
    "This takes you 80.00 GEL over your budget of 200.00 GEL: "
    "the purchase is 150.00 GEL and 70.00 GEL was left.",
    "This would be purchase number 4 in this period; your limit is 3.",
    "This purchase is in USD, but your limits are in GEL.",
    "A limit was broken (payment.unknown): the limit is 1, this purchase asks for 2.",
]


def pair(ka: str, en: str) -> str:
    return f'<span lang="ka">{ka}</span> <span lang="en" class="en">{en}</span>'


async def test_each_broken_limit_renders_georgian_then_english(
    ctx: AppContext, client: httpx2.AsyncClient, sign_in: SignIn
) -> None:
    request_id = await make_pending(ctx, ALL_BROKEN)
    await sign_in(client)
    html = (await client.get(f"/approvals/{request_id}")).text
    section = re.search(r'<section id="broken-limits">(.*?)</section>', html, re.S)
    assert section is not None
    items = re.findall(r"<li>(.*?)</li>", section.group(1), re.S)
    assert items == [pair(ka, en) for ka, en in zip(ALL_BROKEN_KA, ALL_BROKEN_EN, strict=True)]


def test_limit_sentence_unknown_kinds_get_the_generic_pair() -> None:
    generic = "ეს შენაძენი თქვენს ლიმიტს არღვევს."
    cases: list[tuple[Any, str]] = [
        ("not a dict", "A limit was broken."),
        (
            {"rule": "payment.unknown", "limit": None, "requested": 2},
            "A limit was broken (payment.unknown).",
        ),
        (
            {"rule": "payment.unknown", "limit": 1, "requested": 2},
            "A limit was broken (payment.unknown): the limit is 1, this purchase asks for 2.",
        ),
    ]
    for entry, en in cases:
        sentence = approvals.limit_sentence(entry, "GEL")
        assert (sentence.en, sentence.ka) == (en, generic)


@pytest.mark.parametrize(
    ("change", "key"),
    [("card", "no_card"), ("revoked", "set_inactive"), ("expired", "set_expired")],
)
async def test_each_blocker_renders_georgian_then_english(
    ctx: AppContext, client: httpx2.AsyncClient, sign_in: SignIn, change: str, key: str
) -> None:
    request_id = await make_pending(ctx, ALL_BROKEN[:1])
    async with ctx.engines.write.begin() as conn:
        if change == "card":
            await conn.execute(update(cards).values(state="expired"))
        elif change == "revoked":
            await conn.execute(update(mandate_sets).values(state="revoked"))
        else:
            await conn.execute(update(mandate_sets).values(exp=0))
    await sign_in(client)
    html = (await client.get(f"/approvals/{request_id}")).text
    blockers = re.search(r'<div id="blockers"[^>]*>(.*?)</div>', html, re.S)
    assert blockers is not None
    sentence = approvals.BLOCKERS[key]
    expected = f'<p lang="ka">{sentence.ka}</p><p lang="en" class="en">{sentence.en}</p>'
    assert expected in blockers.group(1)
    assert_two_languages(html)


def test_no_template_reads_english_sentences_back() -> None:
    templates = Path(approvals.__file__).parent.parent / "web" / "templates"
    for page in sorted(templates.glob("*.html")):
        source = page.read_text()
        for marker in (
            "ka_broken",
            "ka_blockers",
            "startswith(",
            "over your budget of",
            "under your minimum of",
            "No card is saved",
            "A limit was broken",
        ):
            assert marker not in source, (page.name, marker)


def flash_pairs(html: str) -> list[tuple[str, str]]:
    return re.findall(
        r'<p class="flash flash-\w+" role="status"><span lang="ka">(.*?)</span> '
        r'<span lang="en" class="en">(.*?)</span></p>',
        html,
    )


def assert_flash(html: str, ka: str, en: str) -> None:
    assert flash_pairs(html) == [(ka, en)]
    assert GEORGIAN.search(ka) and not re.search("[A-Za-z]", ka), ka
    assert not GEORGIAN.search(en), en
    assert html.index(ka) < html.index(en)


async def real_proposal(ctx: AppContext) -> str:
    agent = keys.generate_es256()
    body = {
        "agent_jwk": keys.public_jwk(agent),
        "kind": "general",
        "currency": "GEL",
        "amount_max": 10000,
        "shop_ids": ["mock-gateway-a.localhost"],
    }
    proposal = limits.parse_proposal(json.dumps(body).encode(), shop_registry(ctx))
    answer = await limits.create_proposal(
        ctx, proposal, agent_kid=keys.kid_of(agent), key=uuid.uuid4().hex, digest=uuid.uuid4().hex
    )
    return str(answer.body["proposal_id"])


LIMITS_CASES = [
    "confirmed",
    "refused",
    "already_confirmed",
    "already_refused",
    "expired",
    "no_card",
]


@pytest.mark.parametrize("outcome", LIMITS_CASES)
async def test_limits_flash_in_both_languages(
    ctx: AppContext, client: httpx2.AsyncClient, sign_in: SignIn, clock: Any, outcome: str
) -> None:
    seed = Seed(ctx)
    if outcome != "no_card":
        await seed.card()
    state = {"already_confirmed": "confirmed", "already_refused": "refused"}.get(outcome)
    if outcome == "confirmed":
        proposal_id = await real_proposal(ctx)  # confirm signs with the agent's real key
    else:
        proposal_id = await make_proposal(seed, state or "proposed")
    if outcome == "expired":
        clock.advance(1800)
    decision = "refuse" if outcome in ("refused", "already_refused") else "allow"
    csrf = await sign_in(client)
    answer = await client.post(
        f"/limits/{proposal_id}", data={"csrf_token": csrf, "decision": decision}
    )
    assert answer.status_code == 303
    html = (await client.get(f"/limits/{proposal_id}")).text
    ka, en, _ = limits_route.FLASH[outcome]
    assert_flash(html, ka, en)


APPROVAL_CASES = [
    "approved",
    "refused",
    "already_approved",
    "already_refused",
    "expired",
    "no_card",
    "set_inactive",
    "set_expired",
]


@pytest.mark.parametrize("outcome", APPROVAL_CASES)
async def test_approval_flash_in_both_languages(
    ctx: AppContext, client: httpx2.AsyncClient, sign_in: SignIn, clock: Any, outcome: str
) -> None:
    request_id = await make_pending(ctx, ALL_BROKEN[:1])
    async with ctx.engines.write.begin() as conn:
        if outcome == "no_card":
            await conn.execute(update(cards).values(state="expired"))
        elif outcome == "set_inactive":
            await conn.execute(update(mandate_sets).values(state="revoked"))
        elif outcome == "set_expired":
            await conn.execute(update(mandate_sets).values(exp=0))
    if outcome == "expired":
        clock.advance(900)
    csrf = await sign_in(client)
    decision = "refuse" if outcome in ("refused", "already_refused") else "approve"
    path = f"/approvals/{request_id}"
    form = {"csrf_token": csrf, "decision": decision}
    if outcome.startswith("already_"):
        await client.post(path, data=form)
        await client.get(path)  # takes the first flash
    answer = await client.post(path, data=form)
    assert answer.status_code == 303
    html = (await client.get(path)).text
    ka, en, _ = approvals_route.FLASH[outcome]
    assert_flash(html, ka, en)


def test_flash_texts_keep_t29s_wording() -> None:
    assert limits_route.FLASH["confirmed"][:2] == (
        "ლიმიტები ამოქმედდა. დაბრუნდით ჩატში.",
        "Limits active. Return to your chat.",
    )
    assert approvals_route.FLASH["refused"][:2] == (
        "უარი თქვით. თანხა არ გადახდილა.",
        "Refused. Nothing was paid.",
    )
