namespace UcpIntegrator.Domain.Carts;

public readonly record struct CartSessionId(string Value)
{
    public const string Prefix = "cart_";

    public static CartSessionId New() => new(Prefix + Guid.CreateVersion7().ToString("N"));

    public override string ToString() => Value;
}
