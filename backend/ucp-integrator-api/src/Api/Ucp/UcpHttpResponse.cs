using UcpIntegrator.Application.Monitoring;
using System.Text.Json;
using UcpIntegrator.Application.Ucp;
using UcpIntegrator.Application.Ucp.Signatures;

namespace UcpIntegrator.Api.Ucp;

/// <summary>
/// A serialized UCP answer: what is written to the wire and what an idempotency replay writes again. It is signed
/// as it is written (signatures.md, REST Response Signing), so a replay carries a fresh signature. The MCP binding
/// writes its JSON-RPC answers through it too, so they are signed the same way.
/// </summary>
internal sealed record UcpHttpResponse(int StatusCode, byte[] Body, string? Location = null, TimeSpan? RetryAfter = null) : IResult
{
    /// <summary>The challenge of a 401; agent authentication's <c>Signature</c> unless set (a bearer token's, for identity linking).</summary>
    public string? Challenge { get; init; }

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

        if (RetryAfter is { } retryAfter)
        {
            response.Headers.RetryAfter = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        else if (StatusCode == StatusCodes.Status503ServiceUnavailable)
        {
            response.Headers.RetryAfter = "5";
        }

        if (StatusCode == StatusCodes.Status401Unauthorized)
        {
            response.Headers.WWWAuthenticate = Challenge ?? "Signature realm=\"ucp\"";
        }

        await SignAsync(httpContext);
        await response.Body.WriteAsync(Body, httpContext.RequestAborted);
    }

    private async Task SignAsync(HttpContext httpContext)
    {
        var signer = httpContext.RequestServices.GetRequiredService<ResponseSigner>();
        try
        {
            var requestId = httpContext.Response.Headers[UcpHeaders.RequestId].ToString();
            if (await signer.SignAsync(StatusCode, ContentType, Body, requestId, httpContext.RequestAborted) is { } signed)
            {
                httpContext.Response.Headers[ContentDigest.HeaderName] = signed.ContentDigest;
                httpContext.Response.Headers[RequestSignatureVerifier.SignatureInputHeader] = signed.SignatureInput;
                httpContext.Response.Headers[RequestSignatureVerifier.SignatureHeader] = signed.Signature;
            }
            else
            {
                Unsigned(httpContext, "no_key", "no signing key is active");
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The operation has already run: an order may be placed, a card charged. Refusing to answer now would hide
            // that from the agent and invite a retry, so the answer goes out unsigned, and loudly (security review M6).
            Unsigned(httpContext, "error", exception.Message);
        }
    }

    /// <summary>An error in the log and a count the alert rule watches: an agent cannot tell an outage from tampering, the operator must.</summary>
    private static void Unsigned(HttpContext httpContext, string reason, string detail)
    {
        GatewayMetrics.RecordUnsignedResponse(reason);
        UcpResponseLog.Unsigned(httpContext.RequestServices.GetRequiredService<ILogger<UcpHttpResponse>>(), reason, detail);
    }
}
