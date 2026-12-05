namespace UcpIntegrator.Application.Monitoring.Dtos;

/// <summary>One UCP operation in the audit log, without payloads.</summary>
public sealed record AuditEntrySummaryDto(
    Guid Id,
    DateTimeOffset OccurredAt,
    string RequestId,
    string Transport,
    string Operation,
    string Capability,
    string? AgentProfileUrl,
    string? AgentName,
    bool BuyerLinked,
    int StatusCode,
    string Outcome,
    string? ErrorCode,
    string? ResourceId,
    string? ResourceStatus,
    int DurationMs);

/// <param name="NextCursor">Pass back as <c>before</c> for the next, older page; null on the last page.</param>
public sealed record AuditPageDto(IReadOnlyList<AuditEntrySummaryDto> Items, string? NextCursor);

/// <summary>One entry with its masked payloads and the record of who revealed it.</summary>
/// <param name="RequestMasked">The request as received, personal data and secrets masked; null when there was none.</param>
/// <param name="Revealable">The full payloads are kept sealed and an Admin may reveal them.</param>
public sealed record AuditEntryDto(
    AuditEntrySummaryDto Entry,
    string? RequestMasked,
    string? ResponseMasked,
    bool Truncated,
    bool Revealable,
    IReadOnlyList<AuditRevealDto> Reveals);

public sealed record AuditRevealDto(string AdminEmail, DateTimeOffset RevealedAt);

/// <summary>An entry's payloads unmasked, for the Admin whose reveal was just recorded.</summary>
public sealed record RevealedAuditPayloadDto(Guid Id, string? Request, string? Response, DateTimeOffset RevealedAt);
