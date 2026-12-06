import base64
import datetime
import hashlib
import time
from collections.abc import Sequence

import httpx2
import pytest
from http_message_signatures import HTTPMessageSigner, MappingKeyResolver
from http_message_signatures.algorithms import ECDSA_P256_SHA256
from http_message_signatures.httpx2 import adapt_message
from starlette.applications import Starlette
from starlette.requests import Request
from starlette.responses import JSONResponse
from starlette.routing import Route

from ap2_mandates import errors, httpsig, keys
from ap2_mandates.errors import Ap2Error
from ap2_mandates.keys import Jwk

pytestmark = pytest.mark.anyio

ORIGIN = "http://layer.test"
URL = f"{ORIGIN}/agent/v1/payment-requests"
BODY = b'{"amount":8000}'

type Lines = list[tuple[str, str]]


@pytest.fixture(scope="module")
def agent_key() -> Jwk:
    return keys.generate_es256()


@pytest.fixture(scope="module")
def other_key() -> Jwk:
    return keys.generate_es256()


def resolver_for(*jwks: Jwk) -> httpsig.KeyResolver:
    known = {keys.kid_of(jwk): keys.public_jwk(jwk) for jwk in jwks}
    return known.get


def build(
    method: str = "POST",
    url: str = URL,
    body: bytes = BODY,
    headers: dict[str, str] | None = None,
) -> httpx2.Request:
    extra = {"content-type": "application/json"} if body else {}
    return httpx2.Request(method, url, content=body, headers=extra | (headers or {}))


def lines_of(request: httpx2.Request) -> Lines:
    return list(request.headers.multi_items())


def sign_with_auth(request: httpx2.Request, auth: httpsig.SignAuth) -> Lines:
    flow = auth.auth_flow(request)
    assert next(flow) is request
    return lines_of(request)


def sign_by_hand(
    request: httpx2.Request,
    key: Jwk,
    *,
    covered: Sequence[str] | None = None,
    created: int | None = None,
    label: str = "sig1",
    keyid: str | None = None,
    append: bool = False,
) -> Lines:
    """Sign with the library directly, to build requests SignAuth never sends."""
    kid = keyid or keys.kid_of(key)
    private = keys.to_key(key).private_key
    assert private is not None
    signer = HTTPMessageSigner(
        signature_algorithm=ECDSA_P256_SHA256,
        key_resolver=MappingKeyResolver(public_keys={}, private_keys={kid: private}),
    )
    body = request.content
    if body and "content-digest" not in request.headers:
        request.headers["content-digest"] = httpsig.content_digest(body)
    if covered is None:
        covered = httpsig.required_components(
            request.method, str(request.url), lines_of(request), body
        )
    when = datetime.datetime.fromtimestamp(created or int(time.time()), tz=datetime.UTC)
    signer.sign(
        adapt_message(request),
        key_id=kid,
        created=when,
        label=label,
        covered_component_ids=covered,
        append_if_signature_exists=append,
        use_existing_digest="content-digest" in request.headers,
    )
    return lines_of(request)


def verify(
    request: httpx2.Request, lines: Lines, resolve: httpsig.KeyResolver, body: bytes | None = None
) -> httpsig.VerifiedRequest:
    return httpsig.verify_request(
        request.method,
        str(request.url),
        lines,
        request.content if body is None else body,
        resolve,
    )


def refusal(excinfo: pytest.ExceptionInfo[Ap2Error]) -> tuple[str, str | None]:
    return excinfo.value.code, excinfo.value.rule


def without(lines: Lines, *names: str) -> Lines:
    return [(name, value) for name, value in lines if name.lower() not in names]


def replaced(lines: Lines, name: str, value: str) -> Lines:
    return [(n, value if n.lower() == name else v) for n, v in lines]


# Small helpers.


def test_content_digest_is_rfc_9530_sha_256() -> None:
    # RFC 9530, appendix B.1: `{"hello": "world"}` followed by a newline.
    body = b'{"hello": "world"}\n'
    assert httpsig.content_digest(body) == "sha-256=:RK/0qy18MlBSVnWgjwz6lZEWjP/lF5HF9bvEF8FabDg=:"


@pytest.mark.parametrize(
    ("method", "url", "headers", "body", "expected"),
    [
        ("GET", URL, [], b"", ("@method", "@authority", "@path")),
        ("GET", URL + "?x=1", [], b"", ("@method", "@authority", "@path", "@query")),
        (
            "POST",
            URL,
            [("Idempotency-Key", "k")],
            BODY,
            ("@method", "@authority", "@path", "content-type", "content-digest", "idempotency-key"),
        ),
        (
            "GET",
            URL,
            [("Content-Digest", "sha-256=:x:")],
            b"",
            ("@method", "@authority", "@path", "content-type", "content-digest"),
        ),
    ],
    ids=["get", "query", "post", "digest-without-body"],
)
def test_required_components(
    method: str, url: str, headers: Lines, body: bytes, expected: tuple[str, ...]
) -> None:
    assert httpsig.required_components(method, url, headers, body) == expected


def test_sign_auth_refuses_a_public_or_foreign_key(agent_key: Jwk) -> None:
    with pytest.raises(ValueError, match="private"):
        httpsig.SignAuth(keys.public_jwk(agent_key))
    with pytest.raises(ValueError):
        httpsig.SignAuth({"kty": "RSA", "n": "x", "e": "AQAB", "d": "x"})


# Sign, then verify.


def test_post_signed_by_sign_auth_verifies(agent_key: Jwk) -> None:
    auth = httpsig.SignAuth(agent_key)
    request = build(headers={"Idempotency-Key": "idem-1"}, url=URL + "?trace=1")
    lines = sign_with_auth(request, auth)
    result = verify(request, lines, resolver_for(agent_key))
    assert result.keyid == auth.keyid == keys.kid_of(agent_key)
    assert result.label == httpsig.DEFAULT_LABEL
    assert abs(result.created - time.time()) < 5
    assert result.covered_components == (
        "@method",
        "@authority",
        "@path",
        "@query",
        "content-type",
        "content-digest",
        "idempotency-key",
    )
    assert request.headers["content-digest"] == httpsig.content_digest(BODY)
    assert 'alg="ecdsa-p256-sha256"' in request.headers["signature-input"]


def test_include_alg_false_sends_no_alg_and_verifies(agent_key: Jwk) -> None:
    request = build()
    lines = sign_with_auth(request, httpsig.SignAuth(agent_key, include_alg=False))
    assert "alg=" not in request.headers["signature-input"]
    assert verify(request, lines, resolver_for(agent_key)).keyid == keys.kid_of(agent_key)


def test_get_without_body_and_own_label_verifies(agent_key: Jwk) -> None:
    request = build("GET", body=b"")
    lines = sign_with_auth(request, httpsig.SignAuth(agent_key, label="agent"))
    assert "content-digest" not in request.headers
    result = verify(request, lines, resolver_for(agent_key))
    assert result.label == "agent"
    assert result.covered_components == ("@method", "@authority", "@path")


def test_signature_keyid_reads_the_keyid(agent_key: Jwk) -> None:
    request = build()
    lines = sign_with_auth(request, httpsig.SignAuth(agent_key))
    assert httpsig.signature_keyid(lines) == keys.kid_of(agent_key)
    assert httpsig.signature_keyid(dict(lines)) == keys.kid_of(agent_key)


# Content digest (check 0a).


def test_changed_body_is_digest_mismatch(agent_key: Jwk) -> None:
    request = build()
    lines = sign_with_auth(request, httpsig.SignAuth(agent_key))
    with pytest.raises(Ap2Error) as excinfo:
        verify(request, lines, resolver_for(agent_key), body=b'{"amount":9000}')
    assert refusal(excinfo) == (errors.DIGEST_MISMATCH, None)


def test_body_without_content_digest_is_digest_mismatch(agent_key: Jwk) -> None:
    request = build()
    lines = without(sign_with_auth(request, httpsig.SignAuth(agent_key)), "content-digest")
    with pytest.raises(Ap2Error) as excinfo:
        verify(request, lines, resolver_for(agent_key))
    assert excinfo.value.code == errors.DIGEST_MISMATCH


def test_digest_without_sha_256_is_digest_mismatch(agent_key: Jwk) -> None:
    request = build()
    lines = sign_with_auth(request, httpsig.SignAuth(agent_key))
    sha512 = base64.b64encode(hashlib.sha512(BODY).digest()).decode()
    lines = replaced(lines, "content-digest", f"sha-512=:{sha512}:")
    with pytest.raises(Ap2Error) as excinfo:
        verify(request, lines, resolver_for(agent_key))
    assert excinfo.value.code == errors.DIGEST_MISMATCH


# Signature presence and count.


@pytest.mark.parametrize(
    "dropped", [("signature",), ("signature-input",), ("signature", "signature-input")]
)
def test_missing_signature_headers(agent_key: Jwk, dropped: tuple[str, ...]) -> None:
    request = build()
    lines = without(sign_with_auth(request, httpsig.SignAuth(agent_key)), *dropped)
    with pytest.raises(Ap2Error) as excinfo:
        verify(request, lines, resolver_for(agent_key))
    assert refusal(excinfo) == (errors.SIGNATURE_MISSING, None)
    with pytest.raises(Ap2Error) as excinfo:
        httpsig.signature_keyid(lines)
    assert excinfo.value.code == errors.SIGNATURE_MISSING


def test_two_labels_in_one_header_are_refused(agent_key: Jwk) -> None:
    request = build()
    sign_by_hand(request, agent_key, label="sig1")
    lines = sign_by_hand(request, agent_key, label="sig2", append=True)
    assert "sig2=" in request.headers["signature"]
    with pytest.raises(Ap2Error) as excinfo:
        verify(request, lines, resolver_for(agent_key))
    assert refusal(excinfo) == (errors.SIGNATURE_INVALID, errors.RULE_SIGNATURE_MULTIPLE)
    with pytest.raises(Ap2Error) as excinfo:
        httpsig.signature_keyid(lines)
    assert refusal(excinfo) == (errors.SIGNATURE_INVALID, errors.RULE_SIGNATURE_MULTIPLE)


def test_two_signature_lines_are_refused(agent_key: Jwk) -> None:
    first = build()
    lines = sign_by_hand(first, agent_key, label="sig1")
    second = build()
    other = sign_by_hand(second, agent_key, label="sig2")
    for name in ("signature", "signature-input"):
        lines.append((name, dict(other)[name]))
    with pytest.raises(Ap2Error) as excinfo:
        verify(first, lines, resolver_for(agent_key))
    assert refusal(excinfo) == (errors.SIGNATURE_INVALID, errors.RULE_SIGNATURE_MULTIPLE)


@pytest.mark.parametrize(
    ("signature_input", "signature"),
    [
        ("sig1=(", "sig1=:AAAA:"),
        ('sig1=("@method");created=1', "sig1=:AAAA:"),
        ('sig1=("@method");keyid="k"', "other=:AAAA:"),
        ('sig1="@method";keyid="k"', "sig1=:AAAA:"),
    ],
    ids=["malformed", "no-keyid", "labels-differ", "not-inner-list"],
)
def test_signature_keyid_refuses_bad_headers(signature_input: str, signature: str) -> None:
    lines = [("Signature-Input", signature_input), ("Signature", signature)]
    with pytest.raises(Ap2Error) as excinfo:
        httpsig.signature_keyid(lines)
    assert refusal(excinfo) == (errors.SIGNATURE_INVALID, None)


# Keys.


def test_unknown_key_is_key_not_found(agent_key: Jwk, other_key: Jwk) -> None:
    request = build()
    lines = sign_with_auth(request, httpsig.SignAuth(agent_key))
    with pytest.raises(Ap2Error) as excinfo:
        verify(request, lines, resolver_for(other_key))
    assert refusal(excinfo) == (errors.KEY_NOT_FOUND, None)


def test_other_key_under_the_same_keyid_is_signature_invalid(
    agent_key: Jwk, other_key: Jwk
) -> None:
    request = build()
    lines = sign_by_hand(request, other_key, keyid=keys.kid_of(agent_key))
    with pytest.raises(Ap2Error) as excinfo:
        verify(request, lines, resolver_for(agent_key))
    assert refusal(excinfo) == (errors.SIGNATURE_INVALID, None)


def test_changed_covered_value_is_signature_invalid(agent_key: Jwk) -> None:
    request = build(headers={"Idempotency-Key": "idem-1"})
    lines = replaced(
        sign_with_auth(request, httpsig.SignAuth(agent_key)), "idempotency-key", "idem-2"
    )
    with pytest.raises(Ap2Error) as excinfo:
        verify(request, lines, resolver_for(agent_key))
    assert refusal(excinfo) == (errors.SIGNATURE_INVALID, None)


def test_other_path_is_signature_invalid(agent_key: Jwk) -> None:
    request = build()
    lines = sign_with_auth(request, httpsig.SignAuth(agent_key))
    with pytest.raises(Ap2Error) as excinfo:
        httpsig.verify_request(
            "POST", ORIGIN + "/agent/v1/limits/proposals", lines, BODY, resolver_for(agent_key)
        )
    assert refusal(excinfo) == (errors.SIGNATURE_INVALID, None)


def test_other_alg_parameter_is_signature_invalid(agent_key: Jwk) -> None:
    request = build()
    lines = sign_with_auth(request, httpsig.SignAuth(agent_key))
    value = dict(lines)["signature-input"].replace("ecdsa-p256-sha256", "rsa-pss-sha512")
    with pytest.raises(Ap2Error) as excinfo:
        verify(request, replaced(lines, "signature-input", value), resolver_for(agent_key))
    assert refusal(excinfo) == (errors.SIGNATURE_INVALID, None)


# Covered components.


def test_idempotency_key_sent_but_not_covered_is_refused(agent_key: Jwk) -> None:
    request = build(headers={"Idempotency-Key": "idem-1"})
    covered = ("@method", "@authority", "@path", "content-type", "content-digest")
    lines = sign_by_hand(request, agent_key, covered=covered)
    with pytest.raises(Ap2Error) as excinfo:
        verify(request, lines, resolver_for(agent_key))
    assert refusal(excinfo) == (errors.SIGNATURE_INVALID, errors.RULE_SIGNATURE_COMPONENTS)
    assert "idempotency-key" in excinfo.value.message


def test_content_digest_present_but_not_covered_is_refused(agent_key: Jwk) -> None:
    request = build("GET", body=b"", headers={"Content-Digest": httpsig.content_digest(b"")})
    lines = sign_by_hand(request, agent_key, covered=("@method", "@authority", "@path"))
    with pytest.raises(Ap2Error) as excinfo:
        verify(request, lines, resolver_for(agent_key))
    assert refusal(excinfo) == (errors.SIGNATURE_INVALID, errors.RULE_SIGNATURE_COMPONENTS)


def test_body_digest_not_covered_is_refused(agent_key: Jwk) -> None:
    request = build()
    covered = ("@method", "@authority", "@path", "content-type")
    lines = sign_by_hand(request, agent_key, covered=covered)
    with pytest.raises(Ap2Error) as excinfo:
        verify(request, lines, resolver_for(agent_key))
    assert refusal(excinfo) == (errors.SIGNATURE_INVALID, errors.RULE_SIGNATURE_COMPONENTS)


def test_query_not_covered_is_refused(agent_key: Jwk) -> None:
    request = build("GET", url=URL + "?x=1", body=b"")
    lines = sign_by_hand(request, agent_key, covered=("@method", "@authority", "@path"))
    with pytest.raises(Ap2Error) as excinfo:
        verify(request, lines, resolver_for(agent_key))
    assert refusal(excinfo) == (errors.SIGNATURE_INVALID, errors.RULE_SIGNATURE_COMPONENTS)


def test_target_uri_does_not_stand_in_for_the_required_components(agent_key: Jwk) -> None:
    request = build("GET", body=b"")
    lines = sign_by_hand(request, agent_key, covered=("@method", "@target-uri"))
    with pytest.raises(Ap2Error) as excinfo:
        verify(request, lines, resolver_for(agent_key))
    assert excinfo.value.rule == errors.RULE_SIGNATURE_COMPONENTS


# `created`.


def test_missing_created_is_refused(agent_key: Jwk) -> None:
    request = build()
    lines = sign_with_auth(request, httpsig.SignAuth(agent_key))
    value = dict(lines)["signature-input"]
    head, _, rest = value.partition(";created=")
    stripped = head + rest[rest.index(";") :]
    with pytest.raises(Ap2Error) as excinfo:
        verify(request, replaced(lines, "signature-input", stripped), resolver_for(agent_key))
    assert refusal(excinfo) == (errors.SIGNATURE_INVALID, errors.RULE_SIGNATURE_CREATED)


def test_six_minute_old_created_is_refused_with_server_time(agent_key: Jwk) -> None:
    request = build()
    created = int(time.time()) - 360
    lines = sign_by_hand(request, agent_key, created=created)
    with pytest.raises(Ap2Error) as excinfo:
        verify(request, lines, resolver_for(agent_key))
    assert refusal(excinfo) == (errors.SIGNATURE_INVALID, errors.RULE_SIGNATURE_CREATED)
    message = excinfo.value.message
    assert "server time" in message
    assert "allowed age 300 s" in message
    assert str(created) in message


def test_four_minute_old_created_verifies(agent_key: Jwk) -> None:
    request = build()
    lines = sign_by_hand(request, agent_key, created=int(time.time()) - 240)
    assert verify(request, lines, resolver_for(agent_key)).keyid == keys.kid_of(agent_key)


def test_max_age_is_the_callers(agent_key: Jwk) -> None:
    request = build()
    lines = sign_by_hand(request, agent_key, created=int(time.time()) - 120)
    with pytest.raises(Ap2Error) as excinfo:
        httpsig.verify_request(
            "POST", URL, lines, BODY, resolver_for(agent_key), max_age_seconds=60
        )
    assert excinfo.value.rule == errors.RULE_SIGNATURE_CREATED
    assert "allowed age 60 s" in excinfo.value.message


def test_future_created_is_refused(agent_key: Jwk) -> None:
    request = build()
    lines = sign_by_hand(request, agent_key, created=int(time.time()) + 120)
    with pytest.raises(Ap2Error) as excinfo:
        verify(request, lines, resolver_for(agent_key))
    assert refusal(excinfo) == (errors.SIGNATURE_INVALID, errors.RULE_SIGNATURE_CREATED)
    assert "future" in excinfo.value.message
    assert "server time" in excinfo.value.message


def test_created_within_the_clock_skew_verifies(agent_key: Jwk) -> None:
    request = build()
    lines = sign_by_hand(request, agent_key, created=int(time.time()) + 30)
    assert verify(request, lines, resolver_for(agent_key)).keyid == keys.kid_of(agent_key)


# Through an ASGI app, as the agent door receives it.


def door() -> Starlette:
    async def receive(request: Request) -> JSONResponse:
        body = await request.body()
        try:
            keyid = httpsig.signature_keyid(request.headers)
            result = httpsig.verify_request(
                request.method,
                str(request.url),
                request.headers,
                body,
                lambda kid: KNOWN.get(kid),
            )
        except Ap2Error as exc:
            status = 400 if exc.code == errors.DIGEST_MISMATCH else 401
            return JSONResponse({"code": exc.code, "rule": exc.rule}, status_code=status)
        assert result.keyid == keyid
        return JSONResponse({"keyid": result.keyid, "covered": list(result.covered_components)})

    return Starlette(routes=[Route("/agent/v1/{rest:path}", receive, methods=["GET", "POST"])])


KNOWN: dict[str, Jwk] = {}


@pytest.fixture
def known(agent_key: Jwk) -> None:
    KNOWN.clear()
    KNOWN[keys.kid_of(agent_key)] = keys.public_jwk(agent_key)


def client(auth: httpsig.SignAuth | None) -> httpx2.AsyncClient:
    return httpx2.AsyncClient(
        transport=httpx2.ASGITransport(app=door()), base_url=ORIGIN, auth=auth
    )


@pytest.mark.usefixtures("known")
async def test_door_accepts_a_signed_post(agent_key: Jwk) -> None:
    async with client(httpsig.SignAuth(agent_key, include_alg=False)) as http:
        response = await http.post(
            "/agent/v1/payment-requests", json={"amount": 8000}, headers={"Idempotency-Key": "i1"}
        )
    assert response.status_code == 200, response.text
    assert response.json()["keyid"] == keys.kid_of(agent_key)
    assert "idempotency-key" in response.json()["covered"]


@pytest.mark.usefixtures("known")
async def test_door_accepts_a_signed_get_with_query(agent_key: Jwk) -> None:
    async with client(httpsig.SignAuth(agent_key)) as http:
        response = await http.get("/agent/v1/shops", params={"page": "2"})
    assert response.status_code == 200, response.text
    assert response.json()["covered"] == ["@method", "@authority", "@path", "@query"]


@pytest.mark.usefixtures("known")
async def test_door_refuses_an_unsigned_post() -> None:
    async with client(None) as http:
        response = await http.get("/agent/v1/shops")
    assert response.status_code == 401
    assert response.json() == {"code": errors.SIGNATURE_MISSING, "rule": None}


@pytest.mark.usefixtures("known")
async def test_door_refuses_a_replayed_signature_on_another_body(agent_key: Jwk) -> None:
    captured: dict[str, str] = {}

    async def capture(request: httpx2.Request) -> None:
        captured.update(request.headers)

    async with client(httpsig.SignAuth(agent_key)) as http:
        http.event_hooks["request"].append(capture)
        await http.post("/agent/v1/payment-requests", json={"amount": 8000})
    async with client(None) as http:
        response = await http.post(
            "/agent/v1/payment-requests",
            content=b'{"amount":9000}',
            headers={k: v for k, v in captured.items() if k != "content-length"},
        )
    assert response.status_code == 400
    assert response.json()["code"] == errors.DIGEST_MISMATCH


@pytest.mark.usefixtures("known")
async def test_door_refuses_an_unknown_key(other_key: Jwk) -> None:
    async with client(httpsig.SignAuth(other_key)) as http:
        response = await http.get("/agent/v1/shops")
    assert response.status_code == 401
    assert response.json()["code"] == errors.KEY_NOT_FOUND
