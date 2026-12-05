using System.Text;
using UcpIntegrator.Application.Ucp.Http;

namespace UcpIntegrator.Application.Ucp.Signatures;

/// <summary>Builds the RFC 9421 §2.5 signature base from covered components and the signature parameters.</summary>
public static class SignatureBase
{
    /// <param name="signatureParameters">The Signature-Input member: an inner list of component identifiers with the signature parameters.</param>
    /// <param name="failure">Why the base could not be built, e.g. a covered header the message lacks.</param>
    public static bool TryBuild(HttpMessageView message, SfItem signatureParameters, out string signatureBase, out string? failure)
    {
        signatureBase = string.Empty;
        failure = null;
        if (signatureParameters.InnerList is not { } components)
        {
            failure = "the Signature-Input member is not an inner list";
            return false;
        }

        var builder = new StringBuilder();
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (var component in components)
        {
            if (component.Text is not { } name || name.Length == 0 || name.Any(char.IsAsciiLetterUpper))
            {
                failure = "a component identifier is not a lower-case string";
                return false;
            }

            var identifier = StructuredFields.Serialize(component);
            if (!seen.Add(identifier))
            {
                failure = $"the component {identifier} is covered twice";
                return false;
            }

            if (!TryValue(message, name, component, out var value, out failure))
            {
                return false;
            }

            builder.Append(identifier).Append(": ").Append(value).Append('\n');
        }

        builder.Append("\"@signature-params\": ").Append(StructuredFields.Serialize(signatureParameters));
        signatureBase = builder.ToString();
        return true;
    }

    private static bool TryValue(HttpMessageView message, string name, SfItem component, out string value, out string? failure)
    {
        value = string.Empty;
        failure = null;
        if (name[0] == '@')
        {
            if (component.Parameters.Count > 0)
            {
                failure = $"parameters on {name} are not supported";
                return false;
            }

            string? derived = name switch
            {
                "@method" => message.Method,
                "@authority" => message.Authority,
                "@scheme" => message.Scheme?.ToLowerInvariant(),
                "@path" => message.Path is { Length: > 0 } path ? path : message.Path is null ? null : "/",
                "@query" => message.Method is null ? null : "?" + (message.Query ?? string.Empty),
                "@request-target" => message.Path is null ? null : message.Path + (message.Query is null ? string.Empty : "?" + message.Query),
                "@target-uri" => message.Scheme is null || message.Authority is null || message.Path is null
                    ? null
                    : $"{message.Scheme.ToLowerInvariant()}://{message.Authority}{message.Path}{(message.Query is null ? string.Empty : "?" + message.Query)}",
                "@status" => message.Status?.ToString(System.Globalization.CultureInfo.InvariantCulture),
                _ => null,
            };

            if (derived is null)
            {
                failure = $"the derived component {name} is not available";
                return false;
            }

            value = derived;
            return true;
        }

        var field = message.Header(name);
        if (field is null)
        {
            failure = $"the covered header {name} is missing";
            return false;
        }

        var key = component.Parameters.TryGetValue("key", out var keyValue) ? keyValue as string : null;
        var strict = component.Parameters.ContainsKey("sf");
        if (component.Parameters.Keys.Any(p => p is not ("key" or "sf")) || (component.Parameters.ContainsKey("key") && key is null))
        {
            failure = $"the parameters on {name} are not supported";
            return false;
        }

        if (key is null && !strict)
        {
            value = field;
            return true;
        }

        // Structured: the field is re-serialized as a Dictionary, or one member of it is taken (RFC 9421 §2.1.1, §2.1.2).
        if (!StructuredFields.TryParseDictionary(field, out var members))
        {
            failure = $"the header {name} is not a structured dictionary";
            return false;
        }

        if (key is null)
        {
            value = StructuredFields.SerializeDictionary(members);
            return true;
        }

        if (!members.TryGetValue(key, out var member))
        {
            failure = $"the header {name} has no member {key}";
            return false;
        }

        value = StructuredFields.Serialize(member);
        return true;
    }
}
