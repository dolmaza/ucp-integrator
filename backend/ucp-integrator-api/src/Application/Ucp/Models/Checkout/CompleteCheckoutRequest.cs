using System.Text.Json.Nodes;
using UcpIntegrator.Application.Ucp.Models.Common;

namespace UcpIntegrator.Application.Ucp.Models.Checkout;

/// <summary>The body of Complete Checkout (checkout/rest.md, Complete Checkout).</summary>
public sealed record CompleteCheckoutRequest
{
    public CompletePayment? Payment { get; init; }

    /// <summary>Risk signals from the platform; accepted and not interpreted.</summary>
    public JsonObject? RiskSignals { get; init; }

    /// <summary>AP2 data (payment_ap2_mandate.json): the buyer's <c>checkout_mandate</c>.</summary>
    public CompleteAp2? Ap2 { get; init; }
}

public sealed record CompletePayment
{
    public IReadOnlyList<PaymentInstrumentRequest>? Instruments { get; init; }
}

public sealed record CompleteAp2
{
    public string? CheckoutMandate { get; init; }
}

/// <summary>common/types/payment_instrument.json, as an agent submits it.</summary>
public sealed record PaymentInstrumentRequest
{
    public string? Id { get; init; }

    public string? HandlerId { get; init; }

    public string? Type { get; init; }

    public PaymentCredentialRequest? Credential { get; init; }

    public JsonObject? Display { get; init; }

    public UcpPostalAddress? BillingAddress { get; init; }

    public bool? Selected { get; init; }
}

public sealed record PaymentCredentialRequest
{
    public string? Type { get; init; }

    public string? Token { get; init; }
}
