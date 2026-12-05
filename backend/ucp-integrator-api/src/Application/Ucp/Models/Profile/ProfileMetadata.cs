namespace UcpIntegrator.Application.Ucp.Models.Profile;

public sealed record ProfileMetadata(
    string Version,
    IReadOnlyDictionary<string, IReadOnlyList<ServiceDeclaration>> Services,
    IReadOnlyDictionary<string, IReadOnlyList<CapabilityDeclaration>> Capabilities,
    IReadOnlyDictionary<string, IReadOnlyList<object>> PaymentHandlers);
