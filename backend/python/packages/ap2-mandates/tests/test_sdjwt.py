import json

import pytest

from ap2_mandates import b64, errors, hashing, keys, sdjwt
from ap2_mandates.errors import Ap2Error
from ap2_mandates.keys import Jwk

# RFC 9901, section 4.2.1: an object-property disclosure and its digest.
RFC_PROPERTY = "WyJfMjZiYzRMVC1hYzZxMktJNmNCVzVlcyIsICJmYW1pbHlfbmFtZSIsICJNw7ZiaXVzIl0"
RFC_PROPERTY_DIGEST = "X9yH0Ajrdm1Oij4tWso9UzzKJvPoDxwmuEcO3XAdRC0"
# RFC 9901, section 4.2.2 (disclosure) and 4.2.4.2 (its digest): an array element.
RFC_ELEMENT = "WyJsa2x4RjVqTVlsR1RQVW92TU5JdkNBIiwgIkZSIl0"
RFC_ELEMENT_DIGEST = "w0I8EKcdCtUPkGCNUrfwVp2xEgNjtoIDlOxc9-PlOhs"


@pytest.fixture(scope="module")
def consent_key() -> Jwk:
    return keys.generate_es256()


@pytest.fixture(scope="module")
def agent_key() -> Jwk:
    return keys.generate_es256()


def rule_of(excinfo: pytest.ExceptionInfo[Ap2Error]) -> tuple[str, str | None]:
    return excinfo.value.code, excinfo.value.rule


def raw_disclosure(members: object) -> str:
    return b64.encode(json.dumps(members).encode())


def unsigned_jws(header: object, payload: object) -> str:
    def part(value: object) -> str:
        return b64.encode(json.dumps(value).encode())

    return f"{part(header)}.{part(payload)}.{b64.encode(b'sig')}"


# Disclosures.


def test_rfc_property_disclosure_parses_with_its_digest() -> None:
    # RFC 9901, section 4.2.1.
    disclosure = sdjwt.parse_disclosure(RFC_PROPERTY)
    assert (disclosure.salt, disclosure.name, disclosure.value) == (
        "_26bc4LT-ac6q2KI6cBW5es",
        "family_name",
        "Möbius",
    )
    assert disclosure.digest == RFC_PROPERTY_DIGEST


def test_rfc_element_disclosure_parses_with_its_digest() -> None:
    # RFC 9901, sections 4.2.2 and 4.2.4.2.
    disclosure = sdjwt.parse_disclosure(RFC_ELEMENT)
    assert (disclosure.salt, disclosure.name, disclosure.value) == (
        "lklxF5jMYlGTPUovMNIvCA",
        None,
        "FR",
    )
    assert disclosure.digest == RFC_ELEMENT_DIGEST
    assert sdjwt.element_placeholder(disclosure) == {"...": RFC_ELEMENT_DIGEST}


def test_rfc_payload_resolves_both_forms_and_drops_undisclosed_elements() -> None:
    # RFC 9901, sections 4.2.4.1 and 4.2.4.2: `_sd` digests and `{"...": digest}` elements;
    # section 7.1: an array element without a disclosure is removed.
    payload = {
        "_sd": [RFC_PROPERTY_DIGEST, hashing.sd_hash("decoy")],
        "nationalities": [{"...": RFC_ELEMENT_DIGEST}, {"...": hashing.sd_hash("DE")}],
        "iss": "https://issuer.example.com",
        "_sd_alg": "sha-256",
    }
    disclosures = [sdjwt.parse_disclosure(RFC_PROPERTY), sdjwt.parse_disclosure(RFC_ELEMENT)]
    assert sdjwt.resolve(payload, disclosures) == {
        "family_name": "Möbius",
        "nationalities": ["FR"],
        "iss": "https://issuer.example.com",
    }


def test_built_disclosures_parse_back() -> None:
    prop = sdjwt.property_disclosure("checkout_jwt", "a.b.c")
    element = sdjwt.element_disclosure({"id": "shop-a", "name": "Shop A"})
    assert sdjwt.parse_disclosure(prop.text) == prop
    assert sdjwt.parse_disclosure(element.text) == element
    assert len(b64.decode(prop.salt)) == sdjwt.SALT_BYTES
    assert len(b64.decode(sdjwt.new_nonce())) == sdjwt.NONCE_BYTES


def test_dotnet_style_hex_salt_is_accepted() -> None:
    text = raw_disclosure(["0123456789abcdef0123456789abcdef", {"id": "x"}])
    assert sdjwt.parse_disclosure(text).salt == "0123456789abcdef0123456789abcdef"


def test_conceal_elements_keeps_order() -> None:
    placeholders, disclosures = sdjwt.conceal_elements([{"id": "a"}, {"id": "b"}])
    assert [d.value for d in disclosures] == [{"id": "a"}, {"id": "b"}]
    assert placeholders == [{"...": d.digest} for d in disclosures]


@pytest.mark.parametrize("name", ["_sd", "..."])
def test_forbidden_claim_names(name: str) -> None:
    with pytest.raises(ValueError, match="may not name"):
        sdjwt.property_disclosure(name, 1)
    with pytest.raises(Ap2Error) as excinfo:
        sdjwt.parse_disclosure(raw_disclosure(["salt", name, 1]))
    assert rule_of(excinfo) == (errors.MANDATE_INVALID_SIGNATURE, errors.RULE_TOKEN_DISCLOSURES)


@pytest.mark.parametrize(
    "text",
    [
        "not base64!",
        b64.encode(b"not json"),
        raw_disclosure({"salt": "x"}),
        raw_disclosure(["only-salt"]),
        raw_disclosure(["s", "n", "v", "extra"]),
        raw_disclosure([1, "v"]),
        raw_disclosure(["s", 7, "v"]),
        b64.encode(b'["s", NaN]'),
    ],
)
def test_malformed_disclosures_are_refused(text: str) -> None:
    with pytest.raises(Ap2Error) as excinfo:
        sdjwt.parse_disclosure(text)
    assert rule_of(excinfo) == (errors.MANDATE_INVALID_SIGNATURE, errors.RULE_TOKEN_DISCLOSURES)


# Resolution (RFC 9901, section 7.1).


def test_nested_sd_inside_a_disclosed_element_resolves() -> None:
    inner = sdjwt.property_disclosure("checkout_jwt", "h.p.s")
    content = sdjwt.element_disclosure({"vct": "mandate.checkout.1", "_sd": [inner.digest]})
    payload = {"delegate_payload": [sdjwt.element_placeholder(content)], "_sd_alg": "sha-256"}
    assert sdjwt.resolve(payload, [content, inner]) == {
        "delegate_payload": [{"vct": "mandate.checkout.1", "checkout_jwt": "h.p.s"}]
    }


def test_absent_sd_alg_defaults_to_sha_256() -> None:
    element = sdjwt.element_disclosure(1)
    assert sdjwt.resolve({"a": [sdjwt.element_placeholder(element)]}, [element]) == {"a": [1]}


def resolve_error(payload: dict[str, object], disclosures: list[sdjwt.Disclosure]) -> str | None:
    with pytest.raises(Ap2Error) as excinfo:
        sdjwt.resolve(payload, disclosures)
    assert excinfo.value.code == errors.MANDATE_INVALID_SIGNATURE
    return excinfo.value.rule


def test_resolution_refusals() -> None:
    prop = sdjwt.property_disclosure("name", "value")
    element = sdjwt.element_disclosure("value")
    holder = sdjwt.element_placeholder(element)
    cases: list[tuple[dict[str, object], list[sdjwt.Disclosure]]] = [
        ({"_sd": [prop.digest]}, [prop, prop]),  # duplicate disclosure
        ({"_sd": [prop.digest]}, [prop, element]),  # unused disclosure
        ({"_sd": [prop.digest], "name": "clear"}, [prop]),  # shadows a claim
        ({"_sd": [prop.digest, prop.digest]}, [prop]),  # digest met twice
        ({"_sd": [prop.digest], "a": [{"...": prop.digest}]}, [prop]),  # met twice, nested
        ({"a": [holder, holder]}, [element]),  # one element disclosure used twice
        ({"_sd": [hashing.sd_hash("decoy")] * 2}, []),  # an undisclosed digest met twice
        ({"a": [{"...": prop.digest}]}, [prop]),  # property form in an array
        ({"_sd": [element.digest]}, [element]),  # element form in _sd
        ({"_sd": prop.digest}, [prop]),  # _sd not an array
        ({"_sd": [7]}, []),  # digest not a string
        ({"a": [holder], "_sd_alg": "sha-512"}, [element]),  # another _sd_alg
    ]
    for payload, disclosures in cases:
        assert resolve_error(payload, disclosures) == errors.RULE_TOKEN_DISCLOSURES, payload


def test_two_disclosures_of_one_claim_name_shadow_each_other() -> None:
    first = sdjwt.property_disclosure("name", 1)
    second = sdjwt.property_disclosure("name", 2)
    payload: dict[str, object] = {"_sd": [first.digest, second.digest]}
    assert resolve_error(payload, [first, second]) == errors.RULE_TOKEN_DISCLOSURES


# Tokens, presentations and chains.


def test_root_builds_parses_and_verifies(consent_key: Jwk, agent_key: Jwk) -> None:
    placeholders, nested = sdjwt.conceal_elements([{"id": "shop-a"}, {"id": "shop-b"}])
    content = {"vct": "mandate.checkout.open.1", "constraints": [{"allowed": placeholders}]}
    text = sdjwt.build_root(content, nested, key=consent_key)
    token = sdjwt.parse(text)
    assert token.jws.header == {
        "alg": "ES256",
        "typ": "dc+sd-jwt",
        "kid": keys.kid_of(consent_key),
    }
    assert set(token.jws.payload) == {"delegate_payload", "_sd_alg"}
    assert token.presentation == text and text.endswith("~")
    assert [d.text for d in token.disclosures[1:]] == [d.text for d in nested]
    assert token.key_binding is None
    assert token.content() == {
        "vct": "mandate.checkout.open.1",
        "constraints": [{"allowed": [{"id": "shop-a"}, {"id": "shop-b"}]}],
    }
    assert sdjwt.signature_valid(token.issuer_jwt, keys.public_jwk(consent_key))
    assert not sdjwt.signature_valid(token.issuer_jwt, keys.public_jwk(agent_key))
    assert not sdjwt.signature_valid(token.issuer_jwt, {"kty": "EC"})
    assert sdjwt.issuer_jwt(text) == token.issuer_jwt == text.split("~")[0]


def test_left_out_nested_disclosure_counts_as_absent(consent_key: Jwk) -> None:
    placeholders, nested = sdjwt.conceal_elements([{"id": "a"}, {"id": "b"}])
    text = sdjwt.build_root({"allowed": placeholders}, nested, key=consent_key)
    shorter = text.removesuffix(nested[1].text + "~")
    assert sdjwt.parse(shorter).content() == {"allowed": [{"id": "a"}]}


def test_tampered_disclosure_is_unused(consent_key: Jwk) -> None:
    text = sdjwt.build_root({"a": 1}, [], key=consent_key)
    jwt, content, _ = text.split("~")
    forged = sdjwt.presentation(jwt, [raw_disclosure([content, {"a": 2}])])
    with pytest.raises(Ap2Error) as excinfo:
        sdjwt.parse(forged).content()
    assert excinfo.value.rule == errors.RULE_TOKEN_DISCLOSURES


def test_hop_binds_to_the_open_presentation(consent_key: Jwk, agent_key: Jwk) -> None:
    open_text = sdjwt.build_root({"vct": "open"}, [], key=consent_key)
    checkout = sdjwt.property_disclosure("checkout_jwt", "h.p.s")
    hop_text = sdjwt.build_hop(
        {"vct": "closed", "_sd": [checkout.digest]},
        [checkout],
        key=agent_key,
        open_presentation=open_text,
        iat=1767225600,
        aud="https://layer.example",
        nonce="n-1",
    )
    hop = sdjwt.parse(hop_text)
    assert hop.jws.header == {"alg": "ES256", "typ": "kb+sd-jwt"}
    assert hop.jws.payload["sd_hash"] == hashing.sd_hash(open_text)
    assert {k: hop.jws.payload[k] for k in ("iat", "aud", "nonce")} == {
        "iat": 1767225600,
        "aud": "https://layer.example",
        "nonce": "n-1",
    }
    assert hop.content() == {"vct": "closed", "checkout_jwt": "h.p.s"}
    assert sdjwt.signature_valid(hop.issuer_jwt, keys.public_jwk(agent_key))
    chain = sdjwt.join_chain(open_text, hop_text)
    assert chain == open_text[:-1] + "~~" + hop_text
    assert sdjwt.split_chain(chain) == [open_text, hop_text]
    with pytest.raises(ValueError, match="end in ~"):
        sdjwt.build_hop({}, [], key=agent_key, open_presentation="x", iat=0, aud="a", nonce="n")


def test_chain_without_disclosures_and_split_rules() -> None:
    # As SdJwt.SplitChain: the `~` comes back unless the part ends in a Key Binding JWT.
    assert sdjwt.join_chain("R~", "H~D~") == "R~~H~D~"
    assert sdjwt.split_chain("R~~H~D~") == ["R~", "H~D~"]
    assert sdjwt.split_chain("R~D1~~H~") == ["R~D1~", "H~"]
    assert sdjwt.split_chain("R~D1~k.b.j~~H~") == ["R~D1~k.b.j", "H~"]
    assert sdjwt.split_chain("R~D~") == ["R~D~"]
    with pytest.raises(ValueError, match="end in ~"):
        sdjwt.join_chain("R~D", "H~")


def test_trailing_key_binding_jwt_is_kept_apart(consent_key: Jwk) -> None:
    text = sdjwt.build_root({"a": 1}, [], key=consent_key)
    token = sdjwt.parse(text + "kb.jwt.sig")
    assert token.key_binding == "kb.jwt.sig"
    assert token.presentation == text
    with pytest.raises(Ap2Error) as excinfo:
        sdjwt.parse(text + "not-a-jws")
    assert excinfo.value.rule == errors.RULE_TOKEN_FORMAT


def test_more_than_64_disclosures_are_refused(consent_key: Jwk) -> None:
    jwt = sdjwt.issuer_jwt(sdjwt.build_root({"a": 1}, [], key=consent_key))
    many = [sdjwt.element_disclosure(i) for i in range(sdjwt.MAX_DISCLOSURES + 1)]
    assert len(sdjwt.parse(sdjwt.presentation(jwt, many[:-1])).disclosures) == 64
    with pytest.raises(Ap2Error) as excinfo:
        sdjwt.parse(sdjwt.presentation(jwt, many))
    assert rule_of(excinfo) == (errors.MANDATE_INVALID_SIGNATURE, errors.RULE_MANDATE_DISCLOSURES)
    with pytest.raises(ValueError, match="at most 64"):
        sdjwt.build_root({"a": 1}, many[:64], key=consent_key)


def test_delegate_payload_must_be_one_disclosed_object(consent_key: Jwk) -> None:
    one = sdjwt.element_disclosure({"a": 1})
    two = sdjwt.element_disclosure({"b": 2})
    scalar = sdjwt.element_disclosure("text")
    cases = [
        ({"x": 1}, []),
        ({"delegate_payload": [sdjwt.element_placeholder(one)]}, []),
        ({"delegate_payload": [sdjwt.element_placeholder(d) for d in (one, two)]}, [one, two]),
        ({"delegate_payload": [{"a": 1}]}, []),
        ({"delegate_payload": [sdjwt.element_placeholder(scalar)]}, [scalar]),
    ]
    for payload, disclosures in cases:
        jwt = sdjwt.sign_jws({"typ": "dc+sd-jwt"}, payload, consent_key)
        with pytest.raises(Ap2Error) as excinfo:
            sdjwt.parse(sdjwt.presentation(jwt, disclosures)).content()
        assert excinfo.value.rule == errors.RULE_TOKEN_DELEGATE_PAYLOAD, payload


# JWS header rules [R10].


@pytest.mark.parametrize(
    ("header", "rule"),
    [
        ({"alg": "none"}, errors.RULE_TOKEN_ALG),
        ({"alg": "HS256"}, errors.RULE_TOKEN_ALG),
        ({"typ": "dc+sd-jwt"}, errors.RULE_TOKEN_ALG),
        ({"alg": "ES256", "jwk": {"kty": "EC"}}, errors.RULE_TOKEN_HEADER),
    ],
)
def test_refused_headers(header: dict[str, object], rule: str) -> None:
    with pytest.raises(Ap2Error) as excinfo:
        sdjwt.parse(unsigned_jws(header, {"a": 1}) + "~")
    assert rule_of(excinfo) == (errors.MANDATE_INVALID_SIGNATURE, rule)


def test_parse_jws_takes_the_caller_code() -> None:
    with pytest.raises(Ap2Error) as excinfo:
        sdjwt.parse_jws("a.b", code=errors.MERCHANT_AUTHORIZATION_INVALID)
    assert rule_of(excinfo) == (errors.MERCHANT_AUTHORIZATION_INVALID, errors.RULE_TOKEN_FORMAT)


@pytest.mark.parametrize(
    "text",
    [
        "a.b",
        "a..c",
        unsigned_jws(["not", "object"], {"a": 1}),
        unsigned_jws({"alg": "ES256"}, "payload"),
        b64.encode(b'{"alg":"ES256","alg":"ES256"}') + "." + b64.encode(b"{}") + ".c2ln",
    ],
)
def test_malformed_jws_is_refused(text: str) -> None:
    with pytest.raises(Ap2Error) as excinfo:
        sdjwt.parse_jws(text)
    assert excinfo.value.rule == errors.RULE_TOKEN_FORMAT


def test_a_presentation_without_tilde_or_with_empty_disclosure_is_refused(
    consent_key: Jwk,
) -> None:
    jwt = sdjwt.issuer_jwt(sdjwt.build_root({"a": 1}, [], key=consent_key))
    for text in (jwt, jwt + "~~"):
        with pytest.raises(Ap2Error) as excinfo:
            sdjwt.parse(text)
        assert excinfo.value.rule == errors.RULE_TOKEN_FORMAT


def test_sign_jws_refusals(consent_key: Jwk) -> None:
    with pytest.raises(ValueError, match="ES256"):
        sdjwt.sign_jws({"alg": "HS256"}, {}, consent_key)
    with pytest.raises(ValueError, match="jwk"):
        sdjwt.sign_jws({"jwk": {}}, {}, consent_key)
    with pytest.raises(ValueError, match="private"):
        sdjwt.sign_jws({}, {}, keys.public_jwk(consent_key))
    with pytest.raises(ValueError, match="delegate_payload"):
        sdjwt.build_token(
            header={}, content={}, nested=[], key=consent_key, claims={"_sd_alg": "x"}
        )
