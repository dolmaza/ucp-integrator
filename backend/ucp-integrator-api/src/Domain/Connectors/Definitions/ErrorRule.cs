namespace UcpIntegrator.Domain.Connectors.Definitions;

/// <summary>
/// Turns a platform response into a canonical error. <see cref="Status"/> is an exact code (<c>404</c>), a class
/// (<c>4xx</c>) or <c>*</c>; a 2xx rule catches platforms that report failures with a success status.
/// </summary>
public sealed record ErrorRule
{
    public required string Status { get; init; }

    public ErrorCondition? When { get; init; }

    public CanonicalErrorCode Code { get; init; } = CanonicalErrorCode.Unknown;

    /// <summary>Scriban template; sees <c>root</c> (the response body) and <c>status</c>.</summary>
    public string? Message { get; init; }
}
