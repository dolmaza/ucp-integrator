using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using UcpIntegrator.MockShop.Store;

namespace UcpIntegrator.MockShop.Webhooks;

/// <summary>POSTs every order status change to the configured URL, signed the way most shops do: HMAC-SHA256 of the body.</summary>
internal sealed partial class WebhookDispatcher(
    ShopStore store, IHttpClientFactory http, IOptions<ShopOptions> options, ILogger<WebhookDispatcher> logger) : BackgroundService
{
    public const string SignatureHeader = "X-Shop-Signature";

    public static string Sign(string secret, string body) =>
        "sha256=" + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(body)));

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var change in store.Changes.Reader.ReadAllAsync(stoppingToken))
        {
            if (options.Value.Webhooks.Url is not { Length: > 0 } url)
            {
                continue;
            }

            var body = JsonSerializer.Serialize(new Dictionary<string, object>
            {
                ["event"] = "order.updated",
                ["order_id"] = change.OrderId,
                ["status"] = change.Status,
                ["changed_at"] = change.ChangedAt,
            });
            using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            request.Headers.Add(SignatureHeader, Sign(options.Value.Webhooks.Secret, body));

            try
            {
                using var response = await http.CreateClient().SendAsync(request, stoppingToken);
                if (!response.IsSuccessStatusCode)
                {
                    LogRejected(logger, change.OrderId, (int)response.StatusCode);
                }
            }
            catch (HttpRequestException exception)
            {
                LogUnreachable(logger, change.OrderId, exception.Message);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Webhook for order {OrderId} was rejected with {Status}")]
    private static partial void LogRejected(ILogger logger, int orderId, int status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Webhook for order {OrderId} could not be delivered: {Reason}")]
    private static partial void LogUnreachable(ILogger logger, int orderId, string reason);
}
