using System.Text.Json.Nodes;

namespace UcpIntegrator.Infrastructure.IntegrationTests.Connectors.WooCommerce;

/// <summary>
/// Keeps every raw HTTP exchange of the connector client, including the response headers the template reads
/// (Cart-Token, X-WP-TotalPages), so a live run can be replayed by <see cref="WooCommerceTemplateTests"/>.
/// </summary>
internal sealed class ExchangeRecorder : DelegatingHandler
{
    private static readonly string[] KeptHeaders = ["cart-token", "x-wp-totalpages"];

    public List<JsonObject> Exchanges { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var requestBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        var response = await base.SendAsync(request, cancellationToken);
        await response.Content.LoadIntoBufferAsync(cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        var headers = new JsonObject();
        foreach (var name in KeptHeaders)
        {
            if (response.Headers.TryGetValues(name, out var values))
            {
                headers[name] = string.Join(", ", values);
            }
        }

        Exchanges.Add(new JsonObject
        {
            ["method"] = request.Method.Method,
            ["path"] = request.RequestUri!.AbsolutePath,
            ["query"] = request.RequestUri.Query.TrimStart('?'),
            ["body"] = string.IsNullOrEmpty(requestBody) ? null : JsonNode.Parse(requestBody),
            ["status"] = (int)response.StatusCode,
            ["headers"] = headers,
            ["responseBody"] = string.IsNullOrEmpty(body) ? null : JsonNode.Parse(body),
        });
        return response;
    }
}
