namespace UcpIntegrator.Domain.Connectors.Definitions;

/// <summary>
/// How the connector authenticates to the platform. Credentials never appear here: <see cref="SecretRef"/>
/// names a vault entry (the API key, password, client secret or HMAC key, depending on the scheme).
/// </summary>
public sealed record ConnectorAuth
{
    public static readonly ConnectorAuth None = new() { Scheme = AuthScheme.None };

    public AuthScheme Scheme { get; init; }

    public string? SecretRef { get; init; }

    /// <summary>ApiKey: the header that carries the key. Either this or <see cref="QueryParameter"/>.</summary>
    public string? HeaderName { get; init; }

    /// <summary>ApiKey: the query parameter that carries the key.</summary>
    public string? QueryParameter { get; init; }

    /// <summary>Basic: the user name; the password is the secret.</summary>
    public string? Username { get; init; }

    public string? ClientId { get; init; }

    public string? TokenUrl { get; init; }

    public string? Scope { get; init; }

    /// <summary>Hmac: the header that carries the signature (<see cref="HeaderName"/> is reused for it).</summary>
    public string? TimestampHeader { get; init; }

    /// <summary>Hmac: Scriban template of the signed string; sees <c>method</c>, <c>path</c>, <c>query</c>, <c>body</c>, <c>timestamp</c>.</summary>
    public string? PayloadTemplate { get; init; }

    public HmacEncoding Encoding { get; init; } = HmacEncoding.Hex;
}
