namespace UcpIntegrator.Domain.Linking;

public readonly record struct IdentityLinkId(Guid Value)
{
    public static IdentityLinkId New() => new(Guid.CreateVersion7());

    public override string ToString() => Value.ToString();
}
