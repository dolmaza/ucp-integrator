"""The agent door's request signature (RFC 9421; checks 0a and 0b) [E, F, R8d, R10, N11d].

Two dependencies give the verified agent:

    @router.post("/limits/proposals")
    async def propose(agent: ProposalAgent, ...)   # key from the body's `agent_jwk`

    @router.get("/payment-requests/{id}")
    async def read(agent: SignedAgent, ...)        # key stored with the agent's proposals
                                                   # or mandate sets

Both read the raw body, look the key up by `signature_keyid(headers)`, and pass
`request.method`, `str(request.url)` as received (its host is the `@authority` the agent
signed), every header line and the raw body to `httpsig.verify_request`. A refusal raises
the package's `Ap2Error` (400 `digest_mismatch`; 401 `signature_missing`,
`signature_invalid`, `key_not_found`), which the error handler maps. Refusals are logged,
never audited [R8d].
"""

import json
from collections.abc import Awaitable, Callable
from dataclasses import dataclass
from typing import Annotated

from fastapi import Depends, Request

from ap2_mandates import hashing, httpsig, keys
from ap2_mandates.errors import Ap2Error
from flitt_ap2_layer.context import AppContext, Ctx
from flitt_ap2_layer.log import get_logger
from flitt_ap2_layer.services.limits import known_agent_jwk

_log = get_logger("flitt_ap2_layer.api.auth_agent")

type KeyLookup = Callable[[AppContext, str, bytes], Awaitable[dict[str, str] | None]]


@dataclass(frozen=True, slots=True)
class AgentIdentity:
    """A request whose signature verified: the agent's `keyid` (RFC 7638 thumbprint), its
    public JWK, and the raw body the signature covers."""

    keyid: str
    jwk: dict[str, str]
    body: bytes


async def verify_agent(request: Request, ctx: AppContext, lookup: KeyLookup) -> AgentIdentity:
    """Checks 0a and 0b for one request. `lookup(ctx, keyid, body)` gives the public key
    for a `keyid`, or None (`key_not_found`)."""
    body = await request.body()
    try:
        try:
            keyid: str | None = httpsig.signature_keyid(request.headers)
        except Ap2Error:
            keyid = None  # verify_request raises it again, after the digest check (0a)
        jwk = await lookup(ctx, keyid, body) if keyid else None
        verified = httpsig.verify_request(
            request.method,
            str(request.url),
            request.headers,
            body,
            lambda kid: jwk if kid == keyid else None,
            max_age_seconds=ctx.settings.signature_max_age_seconds,
        )
    except Ap2Error as exc:
        _log.warning(
            "agent_request_refused",
            code=exc.code,
            rule=exc.rule,
            method=request.method,
            path=request.url.path,
            keyid=(keyid or "")[:8],
        )
        raise
    if jwk is None:  # verify_request refuses an unknown key; this never happens
        raise RuntimeError("verified without a key")
    return AgentIdentity(keyid=verified.keyid, jwk=jwk, body=body)


async def _key_from_body(_ctx: AppContext, keyid: str, body: bytes) -> dict[str, str] | None:
    """`POST /limits/proposals`: the key is the body's `agent_jwk` (proof of possession),
    taken only when its thumbprint equals `keyid`. Its other members are checked by the
    route (`limits_invalid`, rule `agent_jwk`)."""
    try:
        data = json.loads(body)
        jwk = data["agent_jwk"]
        if hashing.thumbprint(jwk) != keyid:
            return None
        return keys.public_jwk(jwk)
    except Exception:  # noqa: BLE001 - no usable key in the body is `key_not_found`
        return None


async def _key_from_store(ctx: AppContext, keyid: str, _body: bytes) -> dict[str, str] | None:
    """Every later call: the key stored with the agent's mandate sets or proposals."""
    return await known_agent_jwk(ctx, keyid)


async def proposal_agent(request: Request, ctx: Ctx) -> AgentIdentity:
    return await verify_agent(request, ctx, _key_from_body)


async def signed_agent(request: Request, ctx: Ctx) -> AgentIdentity:
    return await verify_agent(request, ctx, _key_from_store)


ProposalAgent = Annotated[AgentIdentity, Depends(proposal_agent)]
"""The verified agent of `POST /agent/v1/limits/proposals`."""

SignedAgent = Annotated[AgentIdentity, Depends(signed_agent)]
"""The verified agent of every other signed agent-door route."""
