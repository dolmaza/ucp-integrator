using System.Net.Http.Headers;
using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Abstractions.Webhooks;
using UcpIntegrator.Application.Ucp;
using UcpIntegrator.Application.Webhooks;

namespace UcpIntegrator.Infrastructure.Webhooks;

/// <summary>
/// Sends order events over the guarded client. The endpoint comes from an agent's profile, so it gets the same SSRF
/// defence as profile fetches: https only, public addresses only (both relaxed for development and conformance runs),
/// no redirects, a timeout, and nothing of the answer read beyond its status.
/// </summary>
internal sealed class WebhookSender(IHttpClientFactory clients, IOptions<UcpOptions> ucpOptions, IOptions<WebhookOptions> options) : IWebhookSender
{
    public const string ClientName = "ucp-webhooks";

    public async Task<WebhookSendResult> SendAsync(
        Uri url, ReadOnlyMemory<byte> body, IReadOnlyDictionary<string, string> headers, CancellationToken cancellationToken)
    {
        if (url.Scheme != Uri.UriSchemeHttps && !(ucpOptions.Value.AllowInsecureProfileUrls && url.Scheme == Uri.UriSchemeHttp))
        {
            return new WebhookSendResult(null, "The webhook URL is not https.");
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new ReadOnlyMemoryContent(body) };
        foreach (var (name, value) in headers)
        {
            if (string.Equals(name, "Content-Type", StringComparison.OrdinalIgnoreCase))
            {
                request.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(value);
            }
            else if (!request.Headers.TryAddWithoutValidation(name, value))
            {
                request.Content.Headers.TryAddWithoutValidation(name, value);
            }
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(options.Value.Timeout);
        try
        {
            using var response = await clients.CreateClient(ClientName).SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            var status = (int)response.StatusCode;
            return response.IsSuccessStatusCode
                ? new WebhookSendResult(status, null)
                : new WebhookSendResult(status, $"The endpoint answered HTTP {status}.");
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return new WebhookSendResult(null, exception is OperationCanceledException
                ? $"The endpoint did not answer within {options.Value.Timeout.TotalSeconds:0} seconds."
                : $"The endpoint could not be reached: {exception.Message}");
        }
    }
}
