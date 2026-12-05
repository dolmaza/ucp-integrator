namespace UcpIntegrator.Application.Abstractions.Webhooks;

/// <summary>POSTs a webhook to an agent platform's endpoint over the SSRF-guarded client: no redirects, a short timeout.</summary>
public interface IWebhookSender
{
    Task<WebhookSendResult> SendAsync(Uri url, ReadOnlyMemory<byte> body, IReadOnlyDictionary<string, string> headers, CancellationToken cancellationToken);
}
