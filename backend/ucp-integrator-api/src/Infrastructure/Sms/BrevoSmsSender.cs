using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Abstractions.Security;
using UcpIntegrator.Application.Abstractions.Sms;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Infrastructure.Sms;

/// <summary>
/// Brevo transactional SMS (<c>POST /v3/transactionalSMS/sms</c>, ADR-0008). The API key is read from the vault on
/// each send, so rotating it in the console takes effect at once. Message text is never logged: it holds codes.
/// </summary>
internal sealed partial class BrevoSmsSender(
    IHttpClientFactory httpClients, IKeyVault vault, IOptions<SmsOptions> options, ILogger<BrevoSmsSender> logger) : ISmsSender
{
    public const string ClientName = "brevo";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    public async Task<bool> IsReadyAsync(CancellationToken cancellationToken) =>
        !string.IsNullOrEmpty(await vault.GetSecretAsync(options.Value.ApiKeySecretName, cancellationToken));

    public async Task<Result<SmsReceipt>> SendAsync(SmsMessage message, CancellationToken cancellationToken)
    {
        var apiKey = await vault.GetSecretAsync(options.Value.ApiKeySecretName, cancellationToken);
        if (string.IsNullOrEmpty(apiKey))
        {
            return SmsErrors.NotConfigured;
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(options.Value.BrevoBaseUrl, "/v3/transactionalSMS/sms"))
        {
            Content = JsonContent.Create(
                new BrevoSms(
                    message.Sender,
                    message.To.TrimStart('+'),
                    message.Text,
                    "transactional",
                    message.Tag,
                    // Georgian (Mkhedruli) needs Unicode; plain ASCII goes as GSM-7, twice the characters a part.
                    message.Text.Any(c => c > 127)),
                options: Json),
        };
        request.Headers.Add("api-key", apiKey);
        request.Headers.Accept.ParseAdd("application/json");

        var client = httpClients.CreateClient(ClientName);
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(options.Value.Timeout);
            using var response = await client.SendAsync(request, timeout.Token);
            if (response.IsSuccessStatusCode)
            {
                var receipt = await response.Content.ReadFromJsonAsync<BrevoReceipt>(Json, cancellationToken);
                return new SmsReceipt(receipt?.Reference ?? receipt?.MessageId?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty);
            }

            var error = await ReadErrorAsync(response, cancellationToken);
            LogRefused(logger, (int)response.StatusCode, error);
            return response.StatusCode == HttpStatusCode.BadRequest ? SmsErrors.Rejected : SmsErrors.Unavailable;
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            LogUnreachable(logger, exception.GetType().Name);
            return SmsErrors.Unavailable;
        }
    }

    private static async Task<string> ReadErrorAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            var error = await response.Content.ReadFromJsonAsync<BrevoError>(Json, cancellationToken);
            return error?.Code ?? "unknown";
        }
        catch (JsonException)
        {
            return "unreadable";
        }
    }

    private sealed record BrevoSms(string Sender, string Recipient, string Content, string Type, string Tag, bool UnicodeEnabled);

    private sealed record BrevoReceipt(string? Reference, long? MessageId);

    private sealed record BrevoError(string? Code, string? Message);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Brevo refused an SMS with {Status}: {Code}")]
    private static partial void LogRefused(ILogger logger, int status, string code);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Brevo could not be reached: {Kind}")]
    private static partial void LogUnreachable(ILogger logger, string kind);
}
