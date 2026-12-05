using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Json.Path;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Abstractions.Orders;
using UcpIntegrator.Application.Abstractions.Security;
using UcpIntegrator.Application.Orders;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Infrastructure.Orders;

internal sealed class PlatformWebhookVerifier(IKeyVault vault, IOptions<PlatformWebhookOptions> options, IHostEnvironment environment)
    : IPlatformWebhookVerifier
{
    public async Task<Result<IReadOnlyList<string>>> VerifyAsync(
        ReadOnlyMemory<byte> body, IReadOnlyDictionary<string, string> headers, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var secret = await vault.GetSecretAsync(settings.SecretName, cancellationToken);
        if (string.IsNullOrEmpty(secret) && environment.IsDevelopment())
        {
            secret = settings.DevelopmentSecret;
        }

        if (!settings.Enabled || string.IsNullOrEmpty(secret))
        {
            return PlatformWebhookErrors.Disabled;
        }

        if (!headers.TryGetValue(settings.SignatureHeader, out var header) || !SignatureMatches(header, body.Span, secret, settings))
        {
            return PlatformWebhookErrors.Unauthorized;
        }

        JsonNode? document;
        try
        {
            document = JsonNode.Parse(body.Span);
        }
        catch (JsonException)
        {
            return PlatformWebhookErrors.Unreadable;
        }

        if (!JsonPath.TryParse(settings.OrderRefPath, out var path))
        {
            throw new InvalidOperationException($"{PlatformWebhookOptions.SectionName}:{nameof(PlatformWebhookOptions.OrderRefPath)} is not a JSONPath.");
        }

        List<string> refs =
        [
            .. path.Evaluate(document).Matches
                .Select(m => m.Value switch
                {
                    JsonValue value when value.TryGetValue<string>(out var text) => text,
                    JsonValue value when value.TryGetValue<long>(out var number) => number.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    _ => null,
                })
                .OfType<string>()
                .Where(r => r.Length is > 0 and <= 512),
        ];
        return refs.Count > 0 ? refs : PlatformWebhookErrors.Unreadable;
    }

    private static bool SignatureMatches(string header, ReadOnlySpan<byte> body, string secret, PlatformWebhookOptions settings)
    {
        var value = header.Trim();
        if (!value.StartsWith(settings.SignaturePrefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        value = value[settings.SignaturePrefix.Length..];
        byte[] given;
        try
        {
            given = string.Equals(settings.SignatureEncoding, "base64", StringComparison.OrdinalIgnoreCase)
                ? Convert.FromBase64String(value)
                : Convert.FromHexString(value);
        }
        catch (FormatException)
        {
            return false;
        }

        var expected = HMACSHA256.HashData(System.Text.Encoding.UTF8.GetBytes(secret), body);
        return CryptographicOperations.FixedTimeEquals(expected, given);
    }
}
