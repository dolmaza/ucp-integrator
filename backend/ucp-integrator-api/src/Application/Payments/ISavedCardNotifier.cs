using UcpIntegrator.Application.Abstractions.Commerce.Models;
using UcpIntegrator.Application.Abstractions.Identity;

namespace UcpIntegrator.Application.Payments;

/// <summary>Tells the buyer each time a saved card is charged without them (ADR-0006); by SMS once Phase 7 adds it.</summary>
public interface ISavedCardNotifier
{
    Task NotifyChargedAsync(LinkedIdentity buyer, string orderRef, Money amount, CancellationToken cancellationToken);
}
