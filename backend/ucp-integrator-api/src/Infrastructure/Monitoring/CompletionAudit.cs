using Microsoft.EntityFrameworkCore;
using UcpIntegrator.Application.Abstractions.Monitoring;
using UcpIntegrator.Infrastructure.Persistence;

namespace UcpIntegrator.Infrastructure.Monitoring;

/// <summary>
/// Keeps a claimed completion's audit entry in the request's own unit of work (security review M10): inserted by the
/// save that claims the session, updated by each save after it. It holds what the session knows; the payloads, the
/// status code and the duration are written over it once the answer exists (<see cref="AuditLog"/>).
/// </summary>
internal sealed class CompletionAudit(UcpIntegratorDbContext db) : ICompletionAudit
{
    /// <summary>The error code of an entry whose call never wrote its answer: the process stopped mid-completion.</summary>
    public const string Interrupted = "completion_interrupted";

    private (string RequestId, string Transport, string Operation, string Capability, DateTimeOffset StartedAt)? _call;
    private AuditEntryRow? _row;
    private Func<string>? _status;

    public Guid? EntryId => _row?.Id;

    public void Describe(string requestId, string transport, string operation, string capability, DateTimeOffset startedAt)
    {
        _call = (requestId, transport, operation, capability, startedAt);
        if (_row is not null)
        {
            db.SavingChanges -= Refresh;
            _row = null;
            _status = null;
        }
    }

    public void Track(string checkoutId, string agentProfileUrl, bool buyerLinked, Func<string> status)
    {
        if (_row is not null || _call is not { } call)
        {
            return;
        }

        _status = status;
        _row = new AuditEntryRow
        {
            Id = Guid.CreateVersion7(call.StartedAt),
            OccurredAt = call.StartedAt,
            RequestId = call.RequestId.Length > 200 ? call.RequestId[..200] : call.RequestId,
            Transport = call.Transport,
            Operation = call.Operation,
            Capability = call.Capability,
            AgentProfileUrl = agentProfileUrl.Length > 2048 ? agentProfileUrl[..2048] : agentProfileUrl,
            BuyerLinked = buyerLinked,
            ResourceId = checkoutId,
        };
        Refresh(this, EventArgs.Empty);
        db.Set<AuditEntryRow>().Add(_row);
        db.SavingChanges += Refresh;
    }

    private void Refresh(object? sender, EventArgs e)
    {
        if (_row is null || _status is null)
        {
            return;
        }

        var status = _status();
        _row.ResourceStatus = status;
        (_row.StatusCode, _row.Outcome, _row.ErrorCode) = status switch
        {
            "complete_in_progress" => (500, AuditOutcomes.Failed, Interrupted),
            "completed" or "requires_escalation" => (200, AuditOutcomes.Success, null),
            _ => (200, AuditOutcomes.Refused, (string?)null),
        };
    }
}
