using UcpIntegrator.Domain.Connectors.Operations;

namespace UcpIntegrator.Domain.Connectors.Manifest;

public sealed record PortSupport(
    CommercePort Port,
    bool Required,
    PortSupportLevel Level,
    IReadOnlyList<string> Operations,
    IReadOnlyList<string> MissingOperations);
