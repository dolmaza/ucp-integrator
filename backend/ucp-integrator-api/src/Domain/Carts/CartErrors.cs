using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Domain.Carts;

public static class CartErrors
{
    public static readonly Error NotFound =
        Error.NotFound("Cart.NotFound", "This cart does not exist, was canceled or has expired.");

    public static readonly Error ChangedConcurrently =
        Error.Conflict("Cart.ChangedConcurrently", "The cart changed while this request was handled. Retry it.");
}
