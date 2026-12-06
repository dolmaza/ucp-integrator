using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using UcpIntegrator.Application.Linking;

namespace UcpIntegrator.Infrastructure.Monitoring;

/// <summary>
/// The audit log's readable copy of a payload (ADR-0018): values under personal-data keys are hidden, a phone keeping
/// its prefix and last two digits and an email its first letter and domain; secrets (credentials, tokens, mandates,
/// signatures) are replaced whole. Keys are matched on UCP's snake_case names, in any object at any depth.
/// </summary>
internal static class PayloadMasker
{
    public const string Redacted = "[redacted]";
    private const string Hidden = "•••";

    /// <summary>Readable output: Georgian text and the mask's dots stay as they are. Shown as text, never as HTML.</summary>
    private static readonly JsonSerializerOptions Output = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static readonly HashSet<string> PersonalKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "first_name", "last_name", "full_name", "given_name", "family_name", "middle_name",
        "street_address", "extended_address", "address_line1", "address_line2", "address_locality", "postal_code",
        "personal_id", "passport_no", "passport_number", "district", "landmark", "birth_date", "date_of_birth",
    };

    private static readonly HashSet<string> PhoneKeys = new(StringComparer.OrdinalIgnoreCase) { "phone", "phone_number", "telephone", "mobile" };

    private static readonly HashSet<string> EmailKeys = new(StringComparer.OrdinalIgnoreCase) { "email", "email_address" };

    private static readonly HashSet<string> SecretKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "credential", "credentials", "token", "authorization", "mandate", "signature", "sd_jwt", "password", "secret",
        "api_key", "cvc", "cvv", "card_number", "pan", "cryptogram", "merchant_authorization",
    };

    /// <returns>The masked JSON, or a note of the size when the payload is not JSON; null for an empty payload.</returns>
    public static string? Mask(ReadOnlySpan<byte> payload)
    {
        if (payload.IsEmpty)
        {
            return null;
        }

        JsonNode? node;
        try
        {
            node = JsonNode.Parse(payload);
        }
        catch (JsonException)
        {
            return $"[not JSON: {payload.Length} bytes]";
        }

        return node is null ? "null" : Walk(node, key: null)?.ToJsonString(Output) ?? "null";
    }

    private static JsonNode? Walk(JsonNode node, string? key)
    {
        if (key is not null && IsSecret(key))
        {
            return JsonValue.Create(Redacted);
        }

        // A personal value is hidden whatever its JSON type: a number or object under "phone_number" is still the
        // buyer's. Only a string keeps a readable part; an array hands the key to its items.
        if (key is not null && IsPersonal(key) && node is not JsonArray)
        {
            return node is JsonValue text && text.GetValueKind() == JsonValueKind.String
                ? JsonValue.Create(MaskText(key, text.GetValue<string>()))
                : JsonValue.Create(Hidden);
        }

        switch (node)
        {
            case JsonObject obj:
                foreach (var (name, value) in obj.ToList())
                {
                    obj[name] = value is null ? null : Walk(value.DeepClone(), name);
                }

                return obj;
            case JsonArray array:
                for (var i = 0; i < array.Count; i++)
                {
                    array[i] = array[i] is { } item ? Walk(item.DeepClone(), key) : null;
                }

                return array;
            default:
                return node;
        }
    }

    private static bool IsPersonal(string key) => PhoneKeys.Contains(key) || EmailKeys.Contains(key) || PersonalKeys.Contains(key);

    private static string MaskText(string key, string text) =>
        PhoneKeys.Contains(key) ? MaskPhone(text) : EmailKeys.Contains(key) ? MaskEmail(text) : Hidden;

    private static bool IsSecret(string key) =>
        SecretKeys.Contains(key) || key.EndsWith("_token", StringComparison.OrdinalIgnoreCase) || key.EndsWith("_mandate", StringComparison.OrdinalIgnoreCase)
        || key.EndsWith("_secret", StringComparison.OrdinalIgnoreCase);

    internal static string MaskPhone(string phone)
    {
        var digits = new StringBuilder(phone.Length);
        foreach (var c in phone)
        {
            if (char.IsAsciiDigit(c))
            {
                digits.Append(c);
            }
        }

        if (phone.TrimStart().StartsWith('+') && digits.Length >= 8)
        {
            return PhoneNumbers.Mask("+" + digits);
        }

        return digits.Length >= 4 ? $"{Hidden}{digits.ToString()[^2..]}" : Hidden;
    }

    internal static string MaskEmail(string email)
    {
        var at = email.LastIndexOf('@');
        return at > 0 && at < email.Length - 1 ? $"{email[0]}{Hidden}{email[at..]}" : Hidden;
    }
}
