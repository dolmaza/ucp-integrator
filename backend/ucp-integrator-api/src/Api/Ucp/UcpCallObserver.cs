using System.Diagnostics;
using System.Text.Json;
using UcpIntegrator.Application.Abstractions.Monitoring;
using UcpIntegrator.Application.Monitoring;

namespace UcpIntegrator.Api.Ucp;

/// <summary>What the pipeline learns about a call as it runs, for <see cref="UcpCallObserver"/>.</summary>
internal sealed class UcpObservation(UcpCall call, UcpRoute route, DateTimeOffset startedAt, long started)
{
    public UcpCall Call { get; } = call;

    public UcpRoute Route { get; } = route;

    public DateTimeOffset StartedAt { get; } = startedAt;

    public long Started { get; } = started;

    /// <summary>Set once negotiation has read the <c>UCP-Agent</c> profile.</summary>
    public string? AgentProfileUrl { get; set; }

    public bool BuyerLinked { get; set; }
}

/// <summary>
/// Measures and audits every UCP operation (ADR-0018): the business metrics for Grafana and one audit entry for the
/// in-app log. Reads only what the answer already carries (its id, status, error code); never throws into the call.
/// </summary>
internal sealed partial class UcpCallObserver(IAuditLog auditLog, TimeProvider clock, ILogger<UcpCallObserver> logger)
{
    private const string Unknown = "unknown";

    public UcpObservation Begin(UcpCall call, UcpRoute route) => new(call, route, clock.GetUtcNow(), Stopwatch.GetTimestamp());

    /// <param name="entryId">The entry the session's transaction already saved for this call, if it claimed one.</param>
    public async ValueTask CompleteAsync(UcpObservation observation, UcpHttpResponse? response, Guid? entryId)
    {
        try
        {
            var record = Record(observation, response);

            // Complete Checkout is where money moves: its entry is written before the answer leaves, not queued,
            // so a full queue cannot drop it (security review M10).
            if (observation.Route.Operation == UcpRoutes.CompleteCheckout.Operation)
            {
                await auditLog.RecordNowAsync(record, entryId, CancellationToken.None);
            }
            else
            {
                auditLog.Record(record);
            }
        }
        catch (Exception exception)
        {
            LogFailed(logger, observation.Route.Operation, exception);
        }
    }

    private static AuditRecord Record(UcpObservation observation, UcpHttpResponse? response)
    {
        var duration = Stopwatch.GetElapsedTime(observation.Started);
        var status = response?.StatusCode ?? StatusCodes.Status500InternalServerError;
        var answer = Inspect(response?.Body);
        var route = observation.Route;
        var outcome = status switch
        {
            >= 500 => AuditOutcomes.Failed,
            >= 400 => AuditOutcomes.Rejected,
            _ when IsRefusal(route.Operation, answer) => AuditOutcomes.Refused,
            _ => AuditOutcomes.Success,
        };

        var call = observation.Call;
        GatewayMetrics.RecordRequest(route.Operation, route.Capability, call.Transport, AgentTag(observation.AgentProfileUrl), outcome, status, duration);
        RecordCheckoutMilestones(route.Operation, status, outcome, answer);

        return new AuditRecord(
            observation.StartedAt,
            call.RequestId,
            call.Transport,
            route.Operation,
            route.Capability,
            observation.AgentProfileUrl,
            observation.BuyerLinked,
            status,
            outcome,
            outcome == AuditOutcomes.Success ? null : answer.ErrorCode,
            answer.ResourceId ?? ResourceIdOf(call),
            answer.ResourceStatus,
            (int)Math.Min(int.MaxValue, duration.TotalMilliseconds),
            call.Payload,
            response?.Body ?? ReadOnlyMemory<byte>.Empty);
    }

    private static void RecordCheckoutMilestones(string operation, int status, string outcome, Answer answer)
    {
        if (operation == UcpRoutes.CreateCheckout.Operation && status == StatusCodes.Status201Created)
        {
            GatewayMetrics.RecordCheckoutOutcome("created");
        }
        else if (operation == UcpRoutes.CompleteCheckout.Operation)
        {
            GatewayMetrics.RecordCheckoutOutcome(answer.ResourceStatus switch
            {
                "completed" when outcome == AuditOutcomes.Success => "completed",
                "requires_escalation" when outcome == AuditOutcomes.Success => "escalated",
                _ => "failed",
            });

            if (answer.ErrorCode is { } code && code.StartsWith("mandate_", StringComparison.Ordinal))
            {
                GatewayMetrics.RecordMandateRejection(code);
            }
        }
    }

    /// <summary>
    /// A business answer that did not do what was asked. Error messages on a resource are mostly prompts the agent works
    /// through (an incomplete checkout's missing address), so they count only when no resource came back, when one is
    /// unrecoverable, or when Complete Checkout neither completed nor sent the buyer to pay.
    /// </summary>
    private static bool IsRefusal(string operation, Answer answer) =>
        answer.ErrorCode is not null
        && (answer.ResourceId is null
            || answer.Unrecoverable
            || (operation == UcpRoutes.CompleteCheckout.Operation && answer.ResourceStatus is not ("completed" or "requires_escalation")));

    /// <summary>The agent's profile host: a bounded set in a single-tenant gateway, unlike the full URL.</summary>
    private static string AgentTag(string? profileUrl) =>
        profileUrl is not null && Uri.TryCreate(profileUrl, UriKind.Absolute, out var uri) ? uri.Host : Unknown;

    /// <summary>The addressed resource when the answer names none (a 404): the MCP tool's id, or the REST path's.</summary>
    internal static string? ResourceIdOf(UcpCall call)
    {
        var parts = call.Operation.Split('\n');
        if (call.Transport == UcpCall.Mcp)
        {
            return parts.Length == 3 && parts[2].Length > 0 ? parts[2] : null;
        }

        var segments = parts[^1].Split('/', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < segments.Length - 1; i++)
        {
            if (segments[i] is "carts" or "checkout-sessions" or "orders")
            {
                return Uri.UnescapeDataString(segments[i + 1]);
            }
        }

        return null;
    }

    private readonly record struct Answer(string? ResourceId, string? ResourceStatus, string? ErrorCode, bool Unrecoverable);

    /// <summary>
    /// The resource's <c>id</c> and <c>status</c>, and the error code: a protocol error's <c>code</c>, or the first
    /// <c>messages[]</c> entry of type error.
    /// </summary>
    private static Answer Inspect(ReadOnlyMemory<byte>? body)
    {
        if (body is not { Length: > 0 } bytes)
        {
            return default;
        }

        try
        {
            using var document = JsonDocument.Parse(bytes);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return default;
            }

            var id = String(root, "id");
            var status = String(root, "status");
            var code = root.TryGetProperty("content", out _) ? String(root, "code") : null;
            var unrecoverable = false;
            if (root.TryGetProperty("messages", out var messages) && messages.ValueKind == JsonValueKind.Array)
            {
                foreach (var message in messages.EnumerateArray())
                {
                    if (message.ValueKind == JsonValueKind.Object && String(message, "type") == "error")
                    {
                        code ??= String(message, "code") ?? "error";
                        unrecoverable |= String(message, "severity") == "unrecoverable";
                    }
                }
            }

            return new Answer(Cap(id), Cap(status), Cap(code), unrecoverable);
        }
        catch (JsonException)
        {
            return default;
        }
    }

    private static string? String(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static string? Cap(string? value) => value is { Length: > 128 } ? value[..128] : value;

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not record the {Operation} call for monitoring")]
    private static partial void LogFailed(ILogger logger, string operation, Exception exception);
}
