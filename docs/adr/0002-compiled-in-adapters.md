# ADR-0002: Code adapters are compiled into the image
Status: Accepted (Q17)

## Decision
Code adapters live in `Infrastructure/Connectors/<Platform>/` and are selected by configuration. There is no runtime plugin loading.

## Consequences
No untrusted code is loaded at runtime, and every adapter is tested in CI. A new adapter requires a release. Runtime plugins can be revisited once outside parties write adapters.
