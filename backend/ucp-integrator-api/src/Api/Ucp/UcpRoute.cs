namespace UcpIntegrator.Api.Ucp;

/// <param name="Capability">The root capability the operation belongs to; without it the call is incompatible.</param>
/// <param name="Idempotent">The operation changes state, so an <c>Idempotency-Key</c> is honored.</param>
internal sealed record UcpRoute(string Capability, bool Idempotent);
