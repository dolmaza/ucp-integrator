"""Agent door: limit proposals (part 03, 2.3 and 2.4; CONTRACTS.md 3.2 and 3.3).

`POST /limits/proposals` is signed by the key in the body's `agent_jwk` and needs an
`Idempotency-Key`: the same key and body replay the stored 201; the same key with another
body is 422 `idempotency_key_reused`. `GET /limits/proposals/{id}` is signed by the
proposing key; any other key gets 404.
"""

from typing import Any

from fastapi import APIRouter, Request
from fastapi.responses import JSONResponse

from flitt_ap2_layer.api import error_codes as ec
from flitt_ap2_layer.api.auth_agent import ProposalAgent, SignedAgent
from flitt_ap2_layer.api.errors import ApiError
from flitt_ap2_layer.context import Ctx
from flitt_ap2_layer.db import idempotency
from flitt_ap2_layer.registry import shop_registry
from flitt_ap2_layer.services import limits

router = APIRouter()

IDEMPOTENCY_HEADER = "idempotency-key"

_BODY_DOC: dict[str, Any] = {
    "requestBody": {
        "required": True,
        "content": {"application/json": {"schema": limits.ProposalBody.model_json_schema()}},
    }
}


@router.post("/limits/proposals", status_code=201, openapi_extra=_BODY_DOC)
async def propose_limits(request: Request, ctx: Ctx, agent: ProposalAgent) -> JSONResponse:
    key = request.headers.get(IDEMPOTENCY_HEADER, "").strip()
    if not key:
        raise ApiError(422, ec.IDEMPOTENCY_KEY_MISSING, message="send an Idempotency-Key header")
    digest = idempotency.request_hash(request.url.path, agent.body)
    stored = await limits.stored_answer(ctx, agent.keyid, key, digest)
    if stored is None:
        proposal = limits.parse_proposal(agent.body, shop_registry(ctx))
        stored = await limits.create_proposal(
            ctx, proposal, agent_kid=agent.keyid, key=key, digest=digest
        )
    return JSONResponse(stored.body, status_code=stored.status_code)


@router.get("/limits/proposals/{proposal_id}")
async def read_proposal(proposal_id: str, ctx: Ctx, agent: SignedAgent) -> dict[str, Any]:
    return await limits.proposal_for_agent(ctx, proposal_id, agent.keyid)
