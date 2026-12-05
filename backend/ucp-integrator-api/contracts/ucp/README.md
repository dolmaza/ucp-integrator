# Vendored UCP contracts

`2026-08-25/` is an unmodified copy of `source/schemas` and `source/services` from
[Universal-Commerce-Protocol/ucp](https://github.com/Universal-Commerce-Protocol/ucp) at tag `v2026-08-25`
(commit `87dd4b1f`), under that repository's Apache-2.0 licence (`2026-08-25/LICENSE`).

The gateway's wire models are hand-written (`src/Application/Ucp/Models`); the end-to-end tests validate every
response against these schemas, so the two cannot drift apart unnoticed. See `docs/research/ucp.md`.

To move to a newer protocol version, copy the new tag's files beside this one and bump `UcpProtocol.Version`.
