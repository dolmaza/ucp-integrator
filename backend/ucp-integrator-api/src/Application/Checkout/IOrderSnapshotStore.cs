using UcpIntegrator.Application.Abstractions.Commerce.Models;
using UcpIntegrator.Domain.Checkout;

namespace UcpIntegrator.Application.Checkout;

/// <summary>The cart and fulfillment options a checkout had when its order was placed.</summary>
public sealed record OrderSnapshot(CanonicalCart Cart, IReadOnlyList<FulfillmentOption> Options);

/// <summary>
/// Keeps what a checkout showed when its order was placed. The platform turns the cart into the order, so from then on
/// the checkout is rendered from this snapshot (sealed, as it holds the buyer's details; ADR-0007).
/// </summary>
public interface IOrderSnapshotStore
{
    /// <summary>Adds the snapshot to the unit of work, to be saved with the session.</summary>
    void Add(CheckoutSessionId id, OrderSnapshot snapshot);

    Task<OrderSnapshot?> GetAsync(CheckoutSessionId id, CancellationToken cancellationToken);
}
