using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Abstractions.Idempotency;
using UcpIntegrator.Application.Agents;
using UcpIntegrator.Application.Linking;
using UcpIntegrator.Application.Ucp;
using UcpIntegrator.Application.Ucp.Models.Common;
using UcpIntegrator.Application.Ucp.Negotiation;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Api.Ucp;

/// <summary>
/// What every UCP REST call goes through: Request-Id echo, negotiation from <c>UCP-Agent</c>, agent admission
/// (body digest, signature or API key, registry status, rate limit), the buyer's identity token if any (identity
/// linking), the capability check, <c>Idempotency-Key</c>
/// replay protection, body binding and the mapping of outcomes onto HTTP.
/// </summary>
internal sealed class UcpPipeline(
    UcpNegotiator negotiator,
    AgentAuthenticator agents,
    LinkedIdentityAuthenticator linkedIdentities,
    OAuthIssuer issuer,
    IIdempotencyStore idempotency,
    IOptions<UcpOptions> options)
{
    private const int MaxBodyBytes = 1024 * 1024;
    private const int MaxIdempotencyKeyLength = 255;

    /// <summary>
    /// How long a claim survives without renewal: long enough to ride out a renewal missed under load, short enough
    /// that a crashed request frees its key soon. The request renews it every <see cref="LeaseRenewal"/> while it runs.
    /// </summary>
    private static readonly TimeSpan Lease = TimeSpan.FromSeconds(60);

    private static readonly TimeSpan LeaseRenewal = TimeSpan.FromSeconds(20);

    public delegate Task<Result<UcpOutcome<TResponse>>> Handler<in TBody, TResponse>(UcpSession ucp, TBody body, CancellationToken cancellationToken)
        where TResponse : class;

    /// <summary>A call with a JSON body.</summary>
    public Task<IResult> RunAsync<TBody, TResponse>(
        HttpContext context, UcpRoute route, Handler<TBody, TResponse> handler, Func<TResponse, string>? location = null)
        where TBody : class
        where TResponse : class =>
        RunCoreAsync(context, route, hasBody: true, handler, location);

    /// <summary>A call without a body (reads and cancels).</summary>
    public Task<IResult> RunAsync<TResponse>(HttpContext context, UcpRoute route, Handler<object, TResponse> handler)
        where TResponse : class =>
        RunCoreAsync(context, route, hasBody: false, handler, location: null);

    private async Task<IResult> RunCoreAsync<TBody, TResponse>(
        HttpContext context, UcpRoute route, bool hasBody, Handler<TBody, TResponse> handler, Func<TResponse, string>? location)
        where TBody : class
        where TResponse : class
    {
        var cancellationToken = context.RequestAborted;
        EchoRequestId(context);

        // Read even when the operation takes no body: its Content-Digest is checked against what was actually sent.
        var body = await ReadBodyAsync(context.Request, cancellationToken);
        if (body is null)
        {
            return UcpProtocolErrors.Of(StatusCodes.Status400BadRequest, UcpErrorCodes.RequestTooLarge, "The request body is too large.").ToResult(context);
        }

        var negotiated = await negotiator.NegotiateAsync(context.Request.Headers[UcpHeaders.Agent], cancellationToken);
        if (negotiated.IsFailure)
        {
            return UcpProtocolErrors.From(negotiated.Error).ToResult(context);
        }

        var ucp = negotiated.Value;
        var admission = await agents.AdmitAsync(HttpMessageViews.From(context.Request, body), new Uri(ucp.AgentProfileUrl), cancellationToken);
        if (!admission.Admitted)
        {
            return (UcpProtocolErrors.From(admission.Error!) with { RetryAfter = admission.RetryAfter }).ToResult(context);
        }

        var bearer = await linkedIdentities.AuthenticateAsync(context.Request.Headers.Authorization, admission.Agent!.Value, cancellationToken);
        if (bearer.Rejected)
        {
            return IdentityRequired(context, ucp, route);
        }

        ucp = ucp with { Buyer = bearer.Identity };
        if (!ucp.Has(route.Capability))
        {
            return UcpHttpResponse.Json(StatusCodes.Status200OK, ucp.Refusal(route.Capability, UcpMessage.Error(
                UcpErrorCodes.CapabilitiesIncompatible, "No compatible capabilities in the intersection.", UcpSeverity.Unrecoverable), null))
                .ToResult(context);
        }

        var key = route.Idempotent ? context.Request.Headers[UcpHeaders.IdempotencyKey].ToString() : string.Empty;
        if (key.Length == 0)
        {
            return (await ExecuteAsync(ucp, hasBody, body, handler, location, cancellationToken)).ToResult(context);
        }

        if (key.Length > MaxIdempotencyKeyLength)
        {
            return UcpProtocolErrors.Of(StatusCodes.Status400BadRequest, UcpErrorCodes.InvalidRequest, "The Idempotency-Key is too long.").ToResult(context);
        }

        // The linked buyer is part of the scope: a key reused under another buyer's token must not replay the first buyer's checkout.
        var scope = Hash(Encoding.UTF8.GetBytes(
            $"{ucp.AgentProfileUrl}\n{ucp.Buyer?.Id ?? "guest"}\n{context.Request.Method}\n{context.Request.Path}\n{key}"));
        var requestHash = Hash(body);
        var claim = await idempotency.ClaimAsync(scope, requestHash, Lease, cancellationToken);
        switch (claim.Outcome)
        {
            case IdempotencyClaimOutcome.Replay:
                var stored = claim.Replay!;
                return new UcpHttpResponse(stored.StatusCode, stored.Body, stored.Location).ToResult(context);
            case IdempotencyClaimOutcome.PayloadMismatch:
                return UcpProtocolErrors.Of(
                    StatusCodes.Status409Conflict, UcpErrorCodes.IdempotencyConflict, "This Idempotency-Key was used with a different request body.")
                    .ToResult(context);
            case IdempotencyClaimOutcome.InProgress:
                return UcpProtocolErrors.Of(
                    StatusCodes.Status409Conflict, UcpErrorCodes.RequestInProgress, "A request with this Idempotency-Key is still being processed.")
                    .ToResult(context);
            case IdempotencyClaimOutcome.StoreUnavailable:
                return UcpProtocolErrors.From(UcpErrors.ServiceUnavailable).ToResult(context);
        }

        var token = claim.Token!;
        UcpHttpResponse response;
        using (var renewal = new CancellationTokenSource())
        {
            var renewing = KeepLeaseAsync(scope, token, renewal.Token);
            try
            {
                response = await ExecuteAsync(ucp, hasBody, body, handler, location, cancellationToken);
            }
            catch
            {
                await StopAsync(renewal, renewing);
                await idempotency.ReleaseAsync(scope, token, CancellationToken.None);
                throw;
            }

            await StopAsync(renewal, renewing);
        }

        if (response.StatusCode >= StatusCodes.Status500InternalServerError)
        {
            await idempotency.ReleaseAsync(scope, token, CancellationToken.None);
        }
        else
        {
            await idempotency.CompleteAsync(
                scope, token, requestHash, new StoredResponse(response.StatusCode, UcpHttpResponse.ContentType, response.Body, response.Location),
                options.Value.IdempotencyRetention, CancellationToken.None);
        }

        return response.ToResult(context);
    }

    /// <summary>
    /// A bearer token that is not good: 401 with a Bearer challenge naming this authorization server (identity linking,
    /// Error Handling), so the agent refreshes it or links the buyer again.
    /// </summary>
    private IResult IdentityRequired(HttpContext context, UcpSession ucp, UcpRoute route)
    {
        var realm = issuer.For($"{context.Request.Scheme}://{context.Request.Host}");
        var body = ucp.Refusal(route.Capability, UcpMessage.Error(
            UcpErrorCodes.IdentityRequired, "The identity token is invalid, expired or revoked. Refresh it or link the buyer's account again.",
            UcpSeverity.RequiresBuyerReview), null);
        return (UcpHttpResponse.Json(StatusCodes.Status401Unauthorized, body) with
        {
            Challenge = $"Bearer realm=\"{realm}\", error=\"invalid_token\", resource_metadata=\"{realm}/.well-known/oauth-protected-resource\"",
        }).ToResult(context);
    }

    /// <summary>Renews the claim while the request runs, so a slow request keeps its key from a retry.</summary>
    private async Task KeepLeaseAsync(string scope, string token, CancellationToken stop)
    {
        using var timer = new PeriodicTimer(LeaseRenewal);
        try
        {
            while (await timer.WaitForNextTickAsync(stop) && await idempotency.RenewAsync(scope, token, Lease, stop))
            {
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
        }
    }

    private static async Task StopAsync(CancellationTokenSource renewal, Task renewing)
    {
        await renewal.CancelAsync();
        await renewing;
    }

    private static async Task<UcpHttpResponse> ExecuteAsync<TBody, TResponse>(
        UcpSession ucp, bool hasBody, byte[] body, Handler<TBody, TResponse> handler, Func<TResponse, string>? location,
        CancellationToken cancellationToken)
        where TBody : class
        where TResponse : class
    {
        TBody? request = null;
        if (hasBody)
        {
            try
            {
                request = JsonSerializer.Deserialize<TBody>(body, UcpJson.Options);
            }
            catch (JsonException exception)
            {
                return UcpProtocolErrors.From(UcpErrors.InvalidRequest(Describe(exception)));
            }

            if (request is null)
            {
                return UcpProtocolErrors.From(UcpErrors.InvalidRequest("The request body must be a JSON object."));
            }
        }

        var result = await handler(ucp, request ?? (TBody)(object)new object(), cancellationToken);
        if (result.IsFailure)
        {
            return UcpProtocolErrors.From(result.Error);
        }

        var outcome = result.Value;
        if (outcome.Refusal is { } refusal)
        {
            return UcpHttpResponse.Json(StatusCodes.Status200OK, refusal);
        }

        return outcome.Created
            ? UcpHttpResponse.Json(StatusCodes.Status201Created, outcome.Resource!, location?.Invoke(outcome.Resource!))
            : UcpHttpResponse.Json(StatusCodes.Status200OK, outcome.Resource!);
    }

    private static void EchoRequestId(HttpContext context)
    {
        var requestId = context.Request.Headers[UcpHeaders.RequestId].ToString();
        context.Response.Headers[UcpHeaders.RequestId] = requestId.Length is > 0 and <= 200 ? requestId : Guid.CreateVersion7().ToString();
    }

    private static async Task<byte[]?> ReadBodyAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        if (request.ContentLength > MaxBodyBytes)
        {
            return null;
        }

        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        int read;
        while ((read = await request.Body.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > MaxBodyBytes)
            {
                return null;
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }

    private static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static string Describe(JsonException exception) =>
        exception.Path is { Length: > 1 } path ? $"The request body is invalid at {path}." : "The request body is not valid JSON for this operation.";
}
