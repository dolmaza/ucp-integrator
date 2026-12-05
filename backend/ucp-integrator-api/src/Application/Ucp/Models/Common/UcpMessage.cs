namespace UcpIntegrator.Application.Ucp.Models.Common;

/// <summary>An error, warning or info message; <see cref="Severity"/> is set on errors only.</summary>
public sealed record UcpMessage
{
    public required string Type { get; init; }

    public string? Code { get; init; }

    /// <summary>RFC 9535 JSONPath into the response, e.g. <c>$.buyer.email</c>.</summary>
    public string? Path { get; init; }

    public required string Content { get; init; }

    public string? Severity { get; init; }

    public static UcpMessage Error(string code, string content, string severity, string? path = null) =>
        new() { Type = "error", Code = code, Content = content, Severity = severity, Path = path };

    public static UcpMessage Warning(string code, string content, string? path = null) =>
        new() { Type = "warning", Code = code, Content = content, Path = path };

    public static UcpMessage Info(string code, string content, string? path = null) =>
        new() { Type = "info", Code = code, Content = content, Path = path };
}
