namespace UcpIntegrator.Application.Abstractions.Monitoring;

/// <summary>
/// The audit entry of a Complete Checkout that claimed its session (security review M10). Unlike the rest of the audit
/// log, which is queued and written in the background, this entry is saved in the same transaction as the session: a
/// payment attempt cannot be stored without it, whatever happens to the process afterwards. One per request.
/// </summary>
public interface ICompletionAudit
{
    /// <summary>The call being served, set before its handler runs.</summary>
    void Describe(string requestId, string transport, string operation, string capability, DateTimeOffset startedAt);

    /// <summary>
    /// Adds the entry to the unit of work, to be saved with the session. Each later save in this request brings it up to
    /// date with <paramref name="status"/>, the checkout's status as agents see it.
    /// </summary>
    void Track(string checkoutId, string agentProfileUrl, bool buyerLinked, Func<string> status);

    /// <summary>The tracked entry's id, for the call's full record to be written over it; null when nothing was claimed.</summary>
    Guid? EntryId { get; }
}
