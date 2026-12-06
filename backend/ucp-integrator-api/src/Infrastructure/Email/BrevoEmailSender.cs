using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Abstractions.Email;
using UcpIntegrator.Application.Abstractions.Security;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Infrastructure.Sms;

namespace UcpIntegrator.Infrastructure.Email;

/// <summary>
/// Brevo transactional email (<c>POST /v3/smtp/email</c>, ADR-0008), with the API key and base URL of the SMS
/// adapter: one Brevo account serves both. The sender address must be verified with Brevo. Message text is never
/// logged: it holds codes.
/// </summary>
internal sealed partial class BrevoEmailSender(
    IHttpClientFactory httpClients, IKeyVault vault, IOptions<SmsOptions> options, ILogger<BrevoEmailSender> logger) : IEmailSender
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    public async Task<bool> IsReadyAsync(CancellationToken cancellationToken) =>
        !string.IsNullOrEmpty(await vault.GetSecretAsync(options.Value.ApiKeySecretName, cancellationToken));

    public async Task<Result<EmailReceipt>> SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        var apiKey = await vault.GetSecretAsync(options.Value.ApiKeySecretName, cancellationToken);
        if (string.IsNullOrEmpty(apiKey))
        {
            return EmailErrors.NotConfigured;
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(options.Value.BrevoBaseUrl, "/v3/smtp/email"))
        {
            Content = JsonContent.Create(
                new BrevoEmail(
                    new BrevoParty(message.From, message.FromName), [new BrevoParty(message.To, null)], message.Subject, message.Text, [message.Tag]),
                options: Json),
        };
        request.Headers.Add("api-key", apiKey);
        request.Headers.Accept.ParseAdd("application/json");

        var client = httpClients.CreateClient(BrevoSmsSender.ClientName);
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(options.Value.Timeout);
            using var response = await client.SendAsync(request, timeout.Token);
            if (response.IsSuccessStatusCode)
            {
                var receipt = await response.Content.ReadFromJsonAsync<BrevoReceipt>(Json, cancellationToken);
                return new EmailReceipt(receipt?.MessageId ?? string.Empty);
            }

            LogRefused(logger, (int)response.StatusCode, await ReadErrorAsync(response, cancellationToken));
            return response.StatusCode == HttpStatusCode.BadRequest ? EmailErrors.Rejected : EmailErrors.Unavailable;
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            LogUnreachable(logger, exception.GetType().Name);
            return EmailErrors.Unavailable;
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

    private sealed record BrevoParty(string Email, string? Name);

    private sealed record BrevoEmail(BrevoParty Sender, BrevoParty[] To, string Subject, string TextContent, string[] Tags);

    private sealed record BrevoReceipt(string? MessageId);

    private sealed record BrevoError(string? Code, string? Message);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Brevo refused an email with {Status}: {Code}")]
    private static partial void LogRefused(ILogger logger, int status, string code);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Brevo could not be reached for an email: {Kind}")]
    private static partial void LogUnreachable(ILogger logger, string kind);
}
