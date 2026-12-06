using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;

namespace UcpIntegrator.Api.EndToEndTests.Ucp;

internal static class UcpJsonClient
{
    /// <summary>Pass as the key to send a state-changing request without one.</summary>
    public const string NoKey = "";

    public static async Task<(HttpResponseMessage Response, JsonObject Body)> SendJsonAsync(
        this HttpClient client, HttpMethod method, string path, object? body = null, string? idempotencyKey = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            request.Content = new StringContent(body is JsonNode node ? node.ToJsonString() : JsonContent.Create(body).ReadAsStringAsync().Result, Encoding.UTF8, "application/json");
        }

        // Every state-changing UCP request carries a key; a test that does not care which gets a fresh one.
        idempotencyKey ??= method == HttpMethod.Get ? NoKey : Guid.NewGuid().ToString();
        if (idempotencyKey.Length > 0)
        {
            request.Headers.Add("Idempotency-Key", idempotencyKey);
        }

        var response = await client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        return (response, text.Length == 0 ? [] : JsonNode.Parse(text)!.AsObject());
    }

    public static Task<(HttpResponseMessage Response, JsonObject Body)> PostJsonAsync(this HttpClient client, string path, object? body = null, string? key = null) =>
        client.SendJsonAsync(HttpMethod.Post, path, body ?? new JsonObject(), key);

    public static Task<(HttpResponseMessage Response, JsonObject Body)> PutJsonAsync(this HttpClient client, string path, object body, string? key = null) =>
        client.SendJsonAsync(HttpMethod.Put, path, body, key);

    public static Task<(HttpResponseMessage Response, JsonObject Body)> GetJsonAsync(this HttpClient client, string path) =>
        client.SendJsonAsync(HttpMethod.Get, path);

    public static string Str(this JsonNode? node) => node!.GetValue<string>();

    public static long Total(this JsonObject resource, string type) =>
        resource["totals"]!.AsArray().Single(t => t!["type"].Str() == type)!["amount"]!.GetValue<long>();
}
