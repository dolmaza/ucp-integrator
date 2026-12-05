using System.Text.RegularExpressions;
using UcpIntegrator.Domain.Connectors.Operations;

namespace UcpIntegrator.Domain.Connectors.Definitions;

/// <summary>
/// Structural checks: what can be judged without parsing templates or JSONPath (the Application layer adds
/// those). A definition with problems can still be saved as a draft, but not tested or published.
/// </summary>
internal static partial class DefinitionRules
{
    private const int MaxTimeoutSeconds = 60;

    private static readonly string[] Methods = ["GET", "POST", "PUT", "PATCH", "DELETE"];

    public static IReadOnlyList<DefinitionProblem> Check(ConnectorDefinition definition)
    {
        List<DefinitionProblem> problems = [];
        void Add(string message, params IEnumerable<string> pointer) => problems.Add(new(DefinitionPointer.Of(pointer), message));

        if (!IsHttpUrl(definition.BaseUrl))
        {
            Add("The base URL must be an absolute http(s) URL.", "baseUrl");
        }

        foreach (var (url, index) in definition.AllowedUrls.Select((u, i) => (u, i)))
        {
            if (!IsHttpUrl(url))
            {
                Add("Allowed URLs must be absolute http(s) URLs.", "allowedUrls", index.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
        }

        if (definition.TimeoutSeconds is < 1 or > MaxTimeoutSeconds)
        {
            Add($"The timeout must be between 1 and {MaxTimeoutSeconds} seconds.", "timeoutSeconds");
        }

        foreach (var name in definition.Variables.Keys.Where(n => !IdentifierPattern().IsMatch(n)))
        {
            Add("Variable names use letters, digits and underscores, and start with a letter.", "variables", name);
        }

        CheckAuth(definition, Add);

        foreach (var (key, operation) in definition.Operations)
        {
            if (!OperationCatalog.IsKnown(key))
            {
                Add($"'{key}' is not an operation of the canonical contract.", "operations", key);
                continue;
            }

            CheckOperation(operation, Add, "operations", key);
        }

        foreach (var key in definition.SampleInputs.Keys.Where(k => !OperationCatalog.IsKnown(k)))
        {
            Add($"'{key}' is not an operation of the canonical contract.", "sampleInputs", key);
        }

        return problems;
    }

    private static void CheckAuth(ConnectorDefinition definition, Action<string, IEnumerable<string>> add)
    {
        var auth = definition.Auth;
        void Require(string? value, string member, string message)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                add(message, ["auth", member]);
            }
        }

        if (!Enum.IsDefined(auth.Scheme))
        {
            add($"'{auth.Scheme}' is not an authentication scheme.", ["auth", "scheme"]);
            return;
        }

        if (auth.Scheme != AuthScheme.None)
        {
            Require(auth.SecretRef, "secretRef", "Choose the vault secret that holds the credential.");
        }

        switch (auth.Scheme)
        {
            case AuthScheme.ApiKey when string.IsNullOrWhiteSpace(auth.HeaderName) == string.IsNullOrWhiteSpace(auth.QueryParameter):
                add("Send the API key in either a header or a query parameter.", ["auth", "headerName"]);
                break;
            case AuthScheme.Basic:
                Require(auth.Username, "username", "Basic authentication needs a user name.");
                break;
            case AuthScheme.OAuth2ClientCredentials:
                Require(auth.ClientId, "clientId", "OAuth 2.0 needs a client id.");
                if (!IsHttpUrl(auth.TokenUrl))
                {
                    add("The token URL must be an absolute http(s) URL.", ["auth", "tokenUrl"]);
                }

                break;
            case AuthScheme.Hmac:
                Require(auth.HeaderName, "headerName", "Name the header that carries the signature.");
                Require(auth.PayloadTemplate, "payloadTemplate", "Describe the string to sign.");
                break;
        }
    }

    private static void CheckOperation(OperationDefinition operation, Action<string, IEnumerable<string>> add, params string[] at)
    {
        if (!Methods.Contains(operation.Method, StringComparer.Ordinal))
        {
            add($"The method must be one of {string.Join(", ", Methods)}.", [.. at, "method"]);
        }

        if (string.IsNullOrWhiteSpace(operation.Path))
        {
            add("The path is required.", [.. at, "path"]);
        }

        if (operation.Body is not null && operation.Method is "GET" or "DELETE")
        {
            add($"A {operation.Method} request carries no body.", [.. at, "body"]);
        }

        if (operation.TimeoutSeconds is < 1 or > MaxTimeoutSeconds)
        {
            add($"The timeout must be between 1 and {MaxTimeoutSeconds} seconds.", [.. at, "timeoutSeconds"]);
        }

        if (operation.Response.DetermineShape() != FieldMappingShape.Fields)
        {
            add("The response maps onto an object: give it fields.", [.. at, "response"]);
        }

        CheckMapping(operation.Response, add, [.. at, "response"]);

        foreach (var (rule, index) in operation.Errors.Select((r, i) => (r, i)))
        {
            string[] rulePointer = [.. at, "errors", index.ToString(System.Globalization.CultureInfo.InvariantCulture)];
            if (!StatusPattern().IsMatch(rule.Status))
            {
                add("Use a status code (404), a class (4xx) or * for any.", [.. rulePointer, "status"]);
            }

            if (rule.When is { } condition)
            {
                if (string.IsNullOrWhiteSpace(condition.Path))
                {
                    add("The condition needs a JSONPath.", [.. rulePointer, "when", "path"]);
                }

                if (condition.Operator is ConditionOperator.EqualTo or ConditionOperator.NotEqualTo && condition.Value is null)
                {
                    add("The comparison needs a value.", [.. rulePointer, "when", "value"]);
                }
            }
        }
    }

    private static void CheckMapping(FieldMapping mapping, Action<string, IEnumerable<string>> add, string[] at)
    {
        switch (mapping.DetermineShape())
        {
            case FieldMappingShape.Ambiguous:
                add("A mapping is either an object (fields) or a list (items), not both.", at);
                return;
            case FieldMappingShape.Value when string.IsNullOrWhiteSpace(mapping.Path) && string.IsNullOrWhiteSpace(mapping.Template):
                add("Map the field with a JSONPath, a template or both.", at);
                return;
            case FieldMappingShape.List when string.IsNullOrWhiteSpace(mapping.Path):
                add("A list mapping needs the JSONPath of its items.", [.. at, "path"]);
                break;
            case FieldMappingShape.List or FieldMappingShape.Fields when mapping.Template is not null:
                add("Only value mappings take a template.", [.. at, "template"]);
                break;
        }

        foreach (var (name, child) in mapping.Fields ?? new Dictionary<string, FieldMapping>())
        {
            CheckMapping(child, add, [.. at, "fields", name]);
        }

        if (mapping.Items is { } items)
        {
            CheckMapping(items, add, [.. at, "items"]);
        }
    }

    private static bool IsHttpUrl(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
        && string.IsNullOrEmpty(uri.UserInfo) && string.IsNullOrEmpty(uri.Fragment);

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9_]{0,63}$")]
    private static partial Regex IdentifierPattern();

    [GeneratedRegex("^([1-5]xx|[1-5][0-9]{2}|\\*)$")]
    private static partial Regex StatusPattern();
}
