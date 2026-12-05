namespace UcpIntegrator.Application.Abstractions.Webhooks;

/// <param name="StatusCode">What the endpoint answered; absent when it could not be reached.</param>
/// <param name="Error">Why the attempt failed, in words for the console; absent on success.</param>
public sealed record WebhookSendResult(int? StatusCode, string? Error)
{
    public bool Succeeded => StatusCode is >= 200 and < 300;
}
