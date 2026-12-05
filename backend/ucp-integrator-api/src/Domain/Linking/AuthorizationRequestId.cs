namespace UcpIntegrator.Domain.Linking;

public readonly record struct AuthorizationRequestId(Guid Value)
{
    public static AuthorizationRequestId New() => new(Guid.NewGuid());

    public override string ToString() => Value.ToString("N");
}
