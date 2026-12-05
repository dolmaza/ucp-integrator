using Microsoft.Extensions.Logging;
using UcpIntegrator.Application.Abstractions.Commerce.Models;
using UcpIntegrator.Application.Abstractions.Identity;
using UcpIntegrator.Application.Ucp.Negotiation;

namespace UcpIntegrator.Application.Payments;

/// <summary>No identity linking yet (PLAN Phase 7): no request acts for a linked buyer.</summary>
internal sealed class NoLinkedIdentity : ILinkedIdentityResolver
{
    public Task<LinkedIdentity?> ResolveAsync(UcpSession ucp, CancellationToken cancellationToken) => Task.FromResult<LinkedIdentity?>(null);
}

/// <summary>Records the charge in the log until a buyer channel exists (SMS, PLAN Phase 7).</summary>
internal sealed partial class LoggingSavedCardNotifier(ILogger<LoggingSavedCardNotifier> logger) : ISavedCardNotifier
{
    public Task NotifyChargedAsync(LinkedIdentity buyer, string orderRef, Money amount, CancellationToken cancellationToken)
    {
        LogCharged(logger, buyer.Id, orderRef, amount.AmountMinor, amount.Currency);
        return Task.CompletedTask;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Saved card charged for linked identity {IdentityId}: order {OrderRef}, {AmountMinor} {Currency}")]
    private static partial void LogCharged(ILogger logger, string identityId, string orderRef, long amountMinor, string currency);
}
