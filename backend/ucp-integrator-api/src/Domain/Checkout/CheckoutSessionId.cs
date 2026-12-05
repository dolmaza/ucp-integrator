namespace UcpIntegrator.Domain.Checkout;

/// <summary>The id agents see, e.g. <c>chk_0193…</c>; opaque to them and never a platform reference.</summary>
public readonly record struct CheckoutSessionId(string Value)
{
    public const string Prefix = "chk_";

    public static CheckoutSessionId New() => new(Prefix + Guid.CreateVersion7().ToString("N"));

    public override string ToString() => Value;
}
