using System.Text.Json;
using UcpIntegrator.Application.Ucp;

namespace UcpIntegrator.Api.Ucp;

/// <summary>A serialized UCP answer: what is written to the wire and what an idempotency replay writes again.</summary>
internal sealed record UcpHttpResponse(int StatusCode, byte[] Body, string? Location = null) : IResult
{
    public const string ContentType = "application/json";

    public static UcpHttpResponse Json<T>(int statusCode, T body, string? location = null) =>
        new(statusCode, JsonSerializer.SerializeToUtf8Bytes(body, UcpJson.Options), location);

    public IResult ToResult(HttpContext context) => this;

    public async Task ExecuteAsync(HttpContext httpContext)
    {
        var response = httpContext.Response;
        response.StatusCode = StatusCode;
        response.ContentType = ContentType;
        response.ContentLength = Body.Length;
        if (Location is not null)
        {
            response.Headers.Location = Location;
        }

        if (StatusCode == StatusCodes.Status503ServiceUnavailable)
        {
            response.Headers.RetryAfter = "5";
        }

        await response.Body.WriteAsync(Body, httpContext.RequestAborted);
    }
}
