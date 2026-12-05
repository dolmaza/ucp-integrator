using UcpIntegrator.Domain.Connectors.Manifest;

namespace UcpIntegrator.Application.Abstractions.Commerce;

/// <summary>
/// The live connector's ports. Optional ports are <c>null</c> when the manifest says the connector can't carry
/// them, so callers fall back (fulfillment rules) instead of failing.
/// </summary>
/// <param name="VersionNumber">The published version serving these ports; caches key on it.</param>
public sealed record CommercePorts(
    int VersionNumber,
    ConnectorManifest Manifest,
    ICatalogPort Catalog,
    ICartPort Cart,
    IOrderPort Order,
    IPaymentPort Payment,
    IFulfillmentPort? Fulfillment,
    ICustomerPort? Customer,
    IOrderEventSource? OrderEvents);
