# AP2 reference vectors

`ap2-reference-vectors.json` holds checkout mandates made by the Python SDK of the AP2 reference repository
(<https://github.com/google-agentic-commerce/AP2>, `code/sdk/python`), not by this repository's own test signer.
`ReferenceInteropTests` runs each one through `CheckoutMandateVerifier` and compares what it read with what the SDK's own
verifier read from the same token (`reference_payloads`). Security review finding M11.

The file records the SDK commit it was made from (`sdk_commit`). The keys in it were made for the vectors and sign
nothing else.

## Regenerate

When AP2 changes its mandate format, regenerate and rerun the tests. Needs `git`, `uv` and Python 3.11 or later.

```sh
git clone https://github.com/google-agentic-commerce/AP2.git /tmp/ap2
uv venv --python 3.12 /tmp/ap2-venv
uv pip install --python /tmp/ap2-venv cryptography==46.0.5 jwcrypto==1.5.6 pydantic==2.12.5 sd-jwt==0.10.4
PYTHONPATH=/tmp/ap2/code/sdk/python /tmp/ap2-venv/bin/python generate_vectors.py     ap2-reference-vectors.json "$(git -C /tmp/ap2 rev-parse HEAD)"
```

The dependency versions are the ones the SDK pins in its `pyproject.toml`. On Windows the interpreter is
`Scripts/python.exe` in the environment.

## What the vectors cover

| Vector | What it is |
| --- | --- |
| `human_present` | one SD-JWT: a closed mandate signed by the platform key |
| `autonomous_sd_hash` | open mandate closed by the agent, hop bound by `sd_hash` |
| `autonomous_issuer_jwt_hash` | the same, bound by `issuer_jwt_hash` |
| `autonomous_constraints` | merchant and line-item constraints, all entries disclosed |
| `autonomous_timed` | both mandates carry `iat` and `exp` |
| `autonomous_redacted` | the agent withholds the selectively disclosable entries of the open mandate |

## Known differences from the SDK

- The SDK accepts chains of any depth. The gateway accepts a closed mandate and at most one open mandate above it.
- The SDK's verifier also reads `delegate_payload` entries written as bare digest strings (its "CMWallet format").
  The gateway reads only the standard SD-JWT array form (`{"...": digest}`), which is what the SDK itself writes.
- The SDK checks `aud` and `nonce` only against values its caller expects. The gateway requires both on every
  delegated hop and requires the closing hop's `aud` to name this business (ADR-0013).
