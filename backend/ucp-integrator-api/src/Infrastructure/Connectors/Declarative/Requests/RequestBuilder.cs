using System.Text;
using System.Text.Json;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Connectors.Definitions;
using UcpIntegrator.Infrastructure.Connectors.Declarative.Outbound;
using UcpIntegrator.Infrastructure.Connectors.Declarative.Templating;

namespace UcpIntegrator.Infrastructure.Connectors.Declarative.Requests;

/// <summary>Renders an operation's request templates into a concrete request and holds it to the connector's allowed URLs.</summary>
internal sealed class RequestBuilder(ScribanSandbox templates)
{
    public const string ErrorCode = "Request.Invalid";

    public Result<PreparedRequest> Build(
        ConnectorDefinition definition, string operationKey, OperationDefinition operation, TemplateScope scope, CancellationToken cancellationToken)
    {
        var at = $"/operations/{operationKey}";
        var globals = scope.ToGlobals();

        var path = templates.Render(operation.Path, globals, cancellationToken);
        if (path.IsFailure)
        {
            return Fail($"{at}/path", path.Error.Message);
        }

        var url = new StringBuilder(IsWebUrl(path.Value.Trim())
            ? path.Value.Trim()
            : $"{definition.BaseUrl.TrimEnd('/')}/{path.Value.Trim().TrimStart('/')}");

        foreach (var (name, template) in operation.Query)
        {
            var value = templates.Render(template, globals, cancellationToken);
            if (value.IsFailure)
            {
                return Fail($"{at}/query/{name}", value.Error.Message);
            }

            if (value.Value.Length > 0)
            {
                url.Append(url.ToString().Contains('?', StringComparison.Ordinal) ? '&' : '?')
                    .Append(Uri.EscapeDataString(name)).Append('=').Append(Uri.EscapeDataString(value.Value));
            }
        }

        if (!Uri.TryCreate(url.ToString(), UriKind.Absolute, out var uri))
        {
            return Fail($"{at}/path", $"'{url}' is not a valid URL.");
        }

        if (!OutboundUrlPolicy.IsAllowed(uri, definition))
        {
            return Fail($"{at}/path", $"{uri.GetLeftPart(UriPartial.Path)} is outside the connector's base URL and allowed URLs.");
        }

        List<KeyValuePair<string, string>> headers = [];
        foreach (var (name, template) in definition.Headers.Concat(operation.Headers))
        {
            var value = templates.Render(template, globals, cancellationToken);
            if (value.IsFailure)
            {
                return Fail($"{at}/headers/{name}", value.Error.Message);
            }

            headers.RemoveAll(h => string.Equals(h.Key, name, StringComparison.OrdinalIgnoreCase));
            headers.Add(new(name, value.Value.Trim()));
        }

        string? body = null;
        if (operation.Body is { } bodyTemplate)
        {
            var rendered = templates.Render(bodyTemplate, globals, cancellationToken);
            if (rendered.IsFailure)
            {
                return Fail($"{at}/body", rendered.Error.Message);
            }

            body = rendered.Value.Trim();
            if (!IsJson(body))
            {
                return Fail($"{at}/body", "The body did not render to valid JSON. Use object.to_json for values that need quoting.");
            }
        }

        return new PreparedRequest(new HttpMethod(operation.Method), uri, headers, body);
    }

    private static bool IsJson(string text)
    {
        try
        {
            using var _ = JsonDocument.Parse(text);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static Result<PreparedRequest> Fail(string at, string message) =>
        Result.Failure<PreparedRequest>(Error.Validation(ErrorCode, $"At {at}: {message}"));

    /// <summary>
    /// A path that is itself a full http(s) URL replaces the base URL. Checked by scheme because on Linux
    /// "/products" also parses as an absolute (file://) URI.
    /// </summary>
    internal static bool IsWebUrl(string path) =>
        Uri.TryCreate(path, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);
}
