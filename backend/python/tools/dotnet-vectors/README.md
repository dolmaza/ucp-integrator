# dotnet-vectors

Writes the .NET interop fixtures in `packages/ap2-mandates/tests/fixtures/dotnet/` (task T07a). Tests read the
committed JSON files and do not need .NET; run this only to regenerate them. Needs the .NET 10 SDK.

From the repository root:

    dotnet run --file backend/python/tools/dotnet-vectors/vectors.cs

An optional argument names another output folder. The output is byte-identical on every run.

`vectors.cs` references the gateway's real `UcpIntegrator.Application` project (`Jcs`, `MerchantAuthorization`,
`CheckoutMandateVerifier`) and copies the builders of the unit-test helpers (`Mandates.cs`, `MandateKey.cs`,
`MandateIssuer.cs`), which live in test projects. The header of `vectors.cs` lists what is copied and from which lines.

**Every key in the fixtures is a test key.** Each private key is derived from a public string (see `keys.json`), and
the private JWKs are committed so Python tests can re-sign. Never use one of them outside tests.
