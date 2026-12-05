using UcpIntegrator.Application.Abstractions.Commerce;
using UcpIntegrator.Application.Abstractions.Identity;
using UcpIntegrator.Application.Payments;
using UcpIntegrator.Application.Ucp.Models.Common;
using UcpIntegrator.Application.Ucp.Models.Profile;

namespace UcpIntegrator.Application.Ucp.Negotiation;

/// <summary>The outcome of negotiating with the calling agent: who it is and what is active for this request.</summary>
/// <param name="Handlers">The payment handlers the store offers (ADR-0005); none before payments are set up.</param>
public sealed record UcpSession(
    string Version,
    string AgentProfileUrl,
    IReadOnlyDictionary<string, CapabilityDeclaration> Capabilities,
    CommercePorts Ports,
    IReadOnlyList<OfferedHandler>? Handlers = null)
{
    public IReadOnlyList<OfferedHandler> PaymentHandlers => Handlers ?? [];

    /// <summary>The buyer whose linked account the request's bearer token names; null for a guest (ADR-0008).</summary>
    public LinkedIdentity? Buyer { get; init; }

    public bool Has(string capability) => Capabilities.ContainsKey(capability);

    /// <summary>The <c>ucp</c> member of a response: the root capability and the active extensions of it.</summary>
    public UcpResponseMetadata Metadata(string rootCapability, bool withPaymentHandlers = false) => new()
    {
        Version = Version,
        Capabilities = Capabilities
            .Where(c => c.Key == rootCapability || c.Value.Extends.Contains(rootCapability))
            .OrderBy(c => c.Key, StringComparer.Ordinal)
            .ToDictionary(c => c.Key, IReadOnlyList<CapabilityVersion> (c) => [new CapabilityVersion(c.Value.Version)]),
        PaymentHandlers = withPaymentHandlers ? Payments.PaymentHandlers.ToWire(PaymentHandlers) : null,
    };

    public UcpErrorResponse Refusal(string rootCapability, UcpMessage message, string? continueUrl) => new()
    {
        Ucp = Metadata(rootCapability) with { Status = "error" },
        Messages = [message],
        ContinueUrl = continueUrl,
    };
}
