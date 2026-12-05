namespace UcpIntegrator.Application.Webhooks.Dtos;

/// <summary>A webhook event as the console shows it; the body is never shown, it carries the buyer's address.</summary>
public sealed record WebhookDeliveryDto(
    Guid Id,
    string OrderRef,
    int OrderRevision,
    string AgentProfileUrl,
    string? AgentName,
    string Url,
    string Status,
    int Attempts,
    DateTimeOffset OccurredAt,
    DateTimeOffset? NextAttemptAt,
    DateTimeOffset? LastAttemptAt,
    int? LastStatusCode,
    string? LastError,
    DateTimeOffset? DeliveredAt,
    DateTimeOffset CreatedAt,
    int Revision);
