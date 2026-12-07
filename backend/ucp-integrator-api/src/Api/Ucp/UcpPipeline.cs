using UcpIntegrator.Application.Abstractions.Monitoring;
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
/// What every UCP call goes through, over REST or MCP: Request-Id echo, negotiation from <c>UCP-Agent</c>, agent admission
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
    UcpCallObserver observer,
    ICompletionAudit completions,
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
        EchoRequestId(context);

        // Read even when the operation takes no body: its Content-Digest is checked against what was actually sent.
        var body = await ReadBodyAsync(context.Request, context.RequestAborted);
        if (body is null)
        {
            return UcpProtocolErrors.Of(StatusCodes.Status400BadRequest, UcpErrorCodes.RequestTooLarge, "The request body is too large.").ToResult(context);
        }

        var call = new UcpCall(
            HttpMessageViews.From(context.Request, body, options.Value.PublicBaseUrl),
            context.Request.Headers[UcpHeaders.Agent],
            context.Request.Headers.Authorization,
            route.Idempotent ? context.Request.Headers[UcpHeaders.IdempotencyKey].ToString() : string.Empty,
            $"{context.Request.Method}\n{context.Request.Path}",
            body,
            $"{context.Request.Scheme}://{context.Request.Host}")
        {
            RequestId = context.Response.Headers[UcpHeaders.RequestId].ToString(),
        };
        return (await ProcessAsync(call, route, hasBody, handler, location, context.RequestAborted)).ToResult(context);
    }

    /// <summary>
    /// The transport-neutral core: one UCP operation from an already read request. REST writes the answer as it is;
    /// MCP wraps it in a JSON-RPC response.
    /// </summary>
    public async Task<UcpHttpResponse> ProcessAsync<TBody, TResponse>(
        UcpCall call, UcpRoute route, bool hasBody, Handler<TBody, TResponse> handler, Func<TResponse, string>? location,
        CancellationToken cancellationToken)
        where TBody : class
        where TResponse : class
    {
        // Measured and audited here, so REST and MCP are covered by one hook (ADR-0018); a throw is recorded as a 500.
        var observation = observer.Begin(call, route);
        completions.Describe(call.RequestId, call.Transport, route.Operation, route.Capability, observation.StartedAt);
        UcpHttpResponse? response = null;
        try
        {
            response = await ProcessCoreAsync(call, route, hasBody, handler, location, observation, cancellationToken);
            return response;
        }
        finally
        {
            await observer.CompleteAsync(observation, response, completions.EntryId);
        }
    }

    private async Task<UcpHttpResponse> ProcessCoreAsync<TBody, TResponse>(
        UcpCall call, UcpRoute route, bool hasBody, Handler<TBody, TResponse> handler, Func<TResponse, string>? location,
        UcpObservation observation, CancellationToken cancellationToken)
        where TBody : class
        where TResponse : class
    {
        // UCP's replay protection (signatures.md; the key is required on these operations in rest.openapi.json): a
        // captured request repeats nothing, because the same key answers the first result. It is checked before the
        // profile is fetched, as any malformed request is.
        if (route.Idempotent && call.IdempotencyKey.Length == 0)
        {
            return UcpProtocolErrors.Of(
                StatusCodes.Status400BadRequest, UcpErrorCodes.InvalidRequest,
                $"{route.Operation} needs an Idempotency-Key: send a unique value (a UUID), and the same one only to retry the same request.");
        }

        var negotiated = await negotiator.NegotiateAsync(call.AgentHeader, cancellationToken);
        if (negotiated.IsFailure)
        {
            return UcpProtocolErrors.From(negotiated.Error);
        }

        var ucp = negotiated.Value;
        observation.AgentProfileUrl = ucp.AgentProfileUrl;
        var admission = await agents.AdmitAsync(call.Message, new Uri(ucp.AgentProfileUrl), cancellationToken);
        if (!admission.Admitted)
        {
            return UcpProtocolErrors.From(admission.Error!) with { RetryAfter = admission.RetryAfter };
        }

        var bearer = await linkedIdentities.AuthenticateAsync(call.Authorization, admission.Agent!.Value, cancellationToken);
        if (bearer.Rejected)
        {
            return IdentityRequired(call.Origin, ucp, route);
        }

        ucp = ucp with { Buyer = bearer.Identity };
        observation.BuyerLinked = ucp.Buyer is not null;
        if (!ucp.Has(route.Capability))
        {
            return UcpHttpResponse.Json(StatusCodes.Status200OK, ucp.Refusal(route.Capability, UcpMessage.Error(
                UcpErrorCodes.CapabilitiesIncompatible, "No compatible capabilities in the intersection.", UcpSeverity.Unrecoverable), null));
        }

        var key = route.Idempotent ? call.IdempotencyKey : string.Empty;
        if (key.Length == 0)
        {
            return await ExecuteAsync(ucp, hasBody, call.Payload, handler, location, cancellationToken);
        }

        if (key.Length > MaxIdempotencyKeyLength)
        {
            return UcpProtocolErrors.Of(StatusCodes.Status400BadRequest, UcpErrorCodes.InvalidRequest, "The Idempotency-Key is too long.");
        }

        // The linked buyer is part of the scope: a key reused under another buyer's token must not replay the first buyer's checkout.
        var scope = Hash(Encoding.UTF8.GetBytes($"{ucp.AgentProfileUrl}\n{ucp.Buyer?.Id ?? "guest"}\n{call.Operation}\n{key}"));
        var requestHash = Hash(call.Payload.Span);
        var claim = await idempotency.ClaimAsync(scope, requestHash, Lease, cancellationToken);
        switch (claim.Outcome)
        {
            case IdempotencyClaimOutcome.Replay:
                var stored = claim.Replay!;
                return new UcpHttpResponse(stored.StatusCode, stored.Body, stored.Location);
            case IdempotencyClaimOutcome.PayloadMismatch:
                return UcpProtocolErrors.Of(
                    StatusCodes.Status409Conflict, UcpErrorCodes.IdempotencyConflict, "This Idempotency-Key was used with a different request body.");
            case IdempotencyClaimOutcome.InProgress:
                return UcpProtocolErrors.Of(
                    StatusCodes.Status409Conflict, UcpErrorCodes.RequestInProgress, "A request with this Idempotency-Key is still being processed.");
            case IdempotencyClaimOutcome.StoreUnavailable:
                return UcpProtocolErrors.From(UcpErrors.ServiceUnavailable);
        }

        var token = claim.Token!;
        UcpHttpResponse response;
        using (var renewal = new CancellationTokenSource())
        {
            var renewing = KeepLeaseAsync(scope, token, renewal.Token);
            try
            {
                response = await ExecuteAsync(ucp, hasBody, call.Payload, handler, location, cancellationToken);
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

        return response;
    }

    /// <summary>
    /// A bearer token that is not good: 401 with a Bearer challenge naming this authorization server (identity linking,
    /// Error Handling), so the agent refreshes it or links the buyer again.
    /// </summary>
    private UcpHttpResponse IdentityRequired(string origin, UcpSession ucp, UcpRoute route)
    {
        var realm = issuer.For(origin);
        var body = ucp.Refusal(route.Capability, UcpMessage.Error(
            UcpErrorCodes.IdentityRequired, "The identity token is invalid, expired or revoked. Refresh it or link the buyer's account again.",
            UcpSeverity.RequiresBuyerReview), null);
        return UcpHttpResponse.Json(StatusCodes.Status401Unauthorized, body) with
        {
            Challenge = $"Bearer realm=\"{realm}\", error=\"invalid_token\", resource_metadata=\"{realm}/.well-known/oauth-protected-resource\"",
        };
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
        UcpSession ucp, bool hasBody, ReadOnlyMemory<byte> body, Handler<TBody, TResponse> handler, Func<TResponse, string>? location,
        CancellationToken cancellationToken)
        where TBody : class
        where TResponse : class
    {
        TBody? request = null;
        if (hasBody)
        {
            try
            {
                request = JsonSerializer.Deserialize<TBody>(body.Span, UcpJson.Options);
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

    internal static void EchoRequestId(HttpContext context)
    {
        var requestId = context.Request.Headers[UcpHeaders.RequestId].ToString();
        context.Response.Headers[UcpHeaders.RequestId] = requestId.Length is > 0 and <= 200 ? requestId : Guid.CreateVersion7().ToString();
    }

    internal static async Task<byte[]?> ReadBodyAsync(HttpRequest request, CancellationToken cancellationToken)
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

    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static string Describe(JsonException exception) =>
        exception.Path is { Length: > 1 } path ? $"The request body is invalid at {path}." : "The request body is not valid JSON for this operation.";
}
