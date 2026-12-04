namespace UcpIntegrator.Domain.Connectors.Operations;

/// <param name="Key">Stable identifier used in connector definitions, e.g. <c>cart.setLines</c>.</param>
/// <param name="Required">Whether a connector must implement it to be published (PLAN §3.1).</param>
/// <param name="ChangesPlatformState">Whether running it creates or changes data on the store, which a test run must warn about.</param>
public sealed record OperationDescriptor(string Key, CommercePort Port, bool Required, bool ChangesPlatformState);
