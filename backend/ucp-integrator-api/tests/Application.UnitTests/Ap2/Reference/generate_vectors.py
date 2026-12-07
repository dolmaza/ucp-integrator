"""Writes checkout mandates made by the AP2 reference SDK, for CheckoutMandateVerifier to verify.

The mandates in ap2-reference-vectors.json come from the Python SDK of
https://github.com/google-agentic-commerce/AP2 (code/sdk/python), not from this
repository's own test signer, so the verifier is checked against what a real
AP2 agent sends. Each one is also verified by the SDK itself before it is
written. See README.md for how to run this.
"""

from __future__ import annotations

import json
import sys
import time

from ap2.sdk.generated.checkout_mandate import CheckoutMandate
from ap2.sdk.generated.open_checkout_mandate import (
    AllowedMerchants,
    Item,
    LineItemRequirements,
    LineItems,
    OpenCheckoutMandate,
)
from ap2.sdk.generated.types.merchant import Merchant
from ap2.sdk.mandate import MandateClient
from ap2.sdk.utils import b64url_encode, compute_sha256_b64url
from cryptography.hazmat.primitives.asymmetric import ec
from jwcrypto.jwk import JWK


AUD = 'https://shop.example'
NONCE = 'chk_reference'


def new_key(kid: str) -> JWK:
    data = json.loads(JWK.from_pyca(ec.generate_private_key(ec.SECP256R1())).export())
    data['kid'] = kid
    return JWK(**data)


def checkout_jwt() -> str:
    """A stand-in for the merchant-signed checkout: the verifier only hashes it."""
    header = b64url_encode(json.dumps({'alg': 'ES256', 'kid': 'business_2026'}).encode())
    body = b64url_encode(json.dumps({'id': 'chk_reference', 'currency': 'USD'}).encode())
    return f'{header}.{body}.{b64url_encode(b"signature")}'


def main(out_path: str, sdk_commit: str) -> None:
    client = MandateClient()
    platform = new_key('platform_2026')
    agent = new_key('agent_key')
    platform_public = json.loads(platform.export_public())
    agent_cnf = {'jwk': json.loads(agent.export_public())}
    now = int(time.time())
    jwt = checkout_jwt()
    closed = lambda **extra: CheckoutMandate(  # noqa: E731
        checkout_jwt=jwt, checkout_hash=compute_sha256_b64url(jwt), **extra
    )
    constraints = [
        AllowedMerchants(
            allowed=[
                Merchant(id='m-1', name='Example Shop'),
                Merchant(id='m-2', name='Other Shop'),
            ]
        ),
        LineItems(
            items=[
                LineItemRequirements(
                    id='req-1',
                    acceptable_items=[
                        Item(id='SKU-A', title='Widget'),
                        Item(id='SKU-B', title='Gadget'),
                    ],
                    quantity=2,
                )
            ]
        ),
    ]

    vectors = []

    def add(name: str, token: str, autonomous: bool, note: str) -> None:
        # The SDK must accept its own mandate before it is offered to ours.
        # A single token is verified with the key itself, a chain with a key provider.
        public = JWK(**platform_public)
        verified = client.verify(
            token=token,
            key_or_provider=(lambda _token: public) if autonomous else public,
            payload_type=None if autonomous else CheckoutMandate,
            expected_aud=AUD if autonomous else None,
            expected_nonce=NONCE if autonomous else None,
        )
        payloads = verified if isinstance(verified, list) else [verified]
        payloads = [p if isinstance(p, dict) else p.mandate_payload for p in payloads]
        payloads = [p if isinstance(p, dict) else p.model_dump(exclude_none=True) for p in payloads]
        vectors.append(
            {
                'name': name,
                'note': note,
                'autonomous': autonomous,
                'token': token,
                'reference_payloads': payloads,
            }
        )

    def open_token(**extra) -> str:
        return client.create(
            payloads=[OpenCheckoutMandate(cnf=agent_cnf, **extra)], issuer_key=platform
        )

    add(
        'human_present',
        client.create(payloads=[closed()], issuer_key=platform),
        False,
        'A closed checkout mandate signed by the platform key: one SD-JWT.',
    )
    add(
        'autonomous_sd_hash',
        client.present(
            holder_key=agent, mandate_token=open_token(constraints=[]),
            payloads=[closed()], aud=AUD, nonce=NONCE,
        ),
        True,
        'An open mandate closed by the agent; the hop commits with sd_hash.',
    )
    add(
        'autonomous_issuer_jwt_hash',
        client.present(
            holder_key=agent, mandate_token=open_token(constraints=[]),
            payloads=[closed()], aud=AUD, nonce=NONCE, hash_mode='issuer_jwt_hash',
        ),
        True,
        'The hop commits with issuer_jwt_hash instead.',
    )
    add(
        'autonomous_constraints',
        client.present(
            holder_key=agent, mandate_token=open_token(constraints=constraints),
            payloads=[closed()], aud=AUD, nonce=NONCE,
        ),
        True,
        'Merchant and line-item constraints, whose arrays are selectively disclosable; all disclosed.',
    )
    add(
        'autonomous_timed',
        client.present(
            holder_key=agent,
            mandate_token=open_token(constraints=constraints, iat=now, exp=now + 86400),
            payloads=[closed(iat=now, exp=now + 3600)], aud=AUD, nonce=NONCE,
        ),
        True,
        'Both mandates carry iat and exp.',
    )

    add(
        'autonomous_redacted',
        client.present(
            holder_key=agent, mandate_token=open_token(constraints=constraints),
            payloads=[closed()], aud=AUD, nonce=NONCE,
            claims_to_disclose={'checkout_jwt': True},
        ),
        True,
        'The agent withholds the selectively disclosable entries of the open mandate (allowed merchants, acceptable items).',
    )

    with open(out_path, 'w', encoding='utf-8', newline='\n') as out:
        json.dump(
            {
                'source': 'https://github.com/google-agentic-commerce/AP2 code/sdk/python',
                'sdk_commit': sdk_commit,
                'generated_at': now,
                'aud': AUD,
                'nonce': NONCE,
                'platform_key': platform_public,
                'agent_key': agent_cnf['jwk'],
                'checkout_jwt': jwt,
                'vectors': vectors,
            },
            out,
            indent=2,
        )
        out.write('\n')
    print(f'{len(vectors)} vectors written to {out_path}')


if __name__ == '__main__':
    main(sys.argv[1], sys.argv[2])
