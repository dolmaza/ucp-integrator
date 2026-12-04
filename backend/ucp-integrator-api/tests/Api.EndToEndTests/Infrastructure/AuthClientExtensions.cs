using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace UcpIntegrator.Api.EndToEndTests.Infrastructure;

internal static class AuthClientExtensions
{
    public const string DevPassword = "Dev!Passw0rd";

    public static Task<HttpResponseMessage> LoginAsync(this HttpClient client, string email, string password) =>
        client.PostAsJsonAsync(new Uri("/admin/auth/login", UriKind.Relative), new { email, password });

    public static async Task<SessionBody> LoginOrFailAsync(this HttpClient client, string email, string password = DevPassword)
    {
        using var response = await client.LoginAsync(email, password);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<SessionBody>())!;
    }

    public static Task<HttpResponseMessage> PostEmptyAsync(this HttpClient client, string path) =>
        client.PostAsync(new Uri(path, UriKind.Relative), content: null);

    public static async Task<HttpResponseMessage> GetWithTokenAsync(this HttpClient client, string path, string? accessToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
        if (accessToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }

        return await client.SendAsync(request);
    }
}
