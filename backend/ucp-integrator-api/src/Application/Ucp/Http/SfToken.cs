namespace UcpIntegrator.Application.Ucp.Http;

/// <summary>An RFC 8941 token: kept apart from a string, which serializes with quotes.</summary>
public sealed record SfToken(string Value)
{
    public override string ToString() => Value;
}
