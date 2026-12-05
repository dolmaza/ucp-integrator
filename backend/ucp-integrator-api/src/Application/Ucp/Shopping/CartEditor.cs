using Microsoft.Extensions.Logging;
using UcpIntegrator.Application.Abstractions.Commerce;
using UcpIntegrator.Application.Abstractions.Commerce.Inputs;
using UcpIntegrator.Application.Abstractions.Commerce.Models;
using UcpIntegrator.Application.Ucp.Mapping;
using UcpIntegrator.Application.Ucp.Models.Common;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Connectors.Definitions;

namespace UcpIntegrator.Application.Ucp.Shopping;

/// <summary>
/// Applies an agent's lines, buyer and discount codes to the platform cart. A change the platform refuses
/// leaves the cart as it was and adds a message; only store faults fail the operation.
/// </summary>
internal sealed class CartEditor(ILogger<CartEditor> logger)
{
    public async Task<Result<CanonicalCart>> SetLinesAsync(
        ICartPort port, CanonicalCart cart, IReadOnlyList<CartLineInput> lines, ICollection<UcpMessage> messages, CancellationToken cancellationToken)
    {
        if (LineItemMapping.SameLines(cart.Lines, lines))
        {
            return cart;
        }

        var updated = await port.SetLinesAsync(new SetCartLinesInput(cart.Ref, lines), cancellationToken);
        if (updated.IsSuccess)
        {
            return updated;
        }

        if (!PlatformFailures.IsRefusal(updated.Error))
        {
            return PlatformFailures.Unavailable(logger, "cart.setLines", updated.Error);
        }

        messages.Add(LineRefusal(updated.Error, UcpSeverity.Recoverable));
        return cart;
    }

    public static UcpMessage LineRefusal(Error error, string severity) => error.Is(CanonicalErrorCode.OutOfStock)
        ? UcpMessage.Error(UcpErrorCodes.OutOfStock, "A requested item is out of stock in the requested quantity.", severity, "$.line_items")
        : UcpMessage.Error(UcpErrorCodes.ItemUnavailable, "A requested item cannot be purchased.", severity, "$.line_items");

    public async Task<Result<CanonicalCart>> SetBuyerAsync(
        ICartPort port, CanonicalCart cart, UcpBuyer? buyer, bool withIdentity, ICollection<UcpMessage> messages, CancellationToken cancellationToken)
    {
        if (buyer is null)
        {
            return cart;
        }

        var requested = BuyerMapping.ToCanonical(buyer, withIdentity, cart.Buyer);
        if (requested == cart.Buyer)
        {
            return cart;
        }

        var updated = await port.SetBuyerAsync(new SetCartBuyerInput(cart.Ref, requested), cancellationToken);
        if (updated.IsSuccess)
        {
            return updated;
        }

        if (!PlatformFailures.IsRefusal(updated.Error))
        {
            return PlatformFailures.Unavailable(logger, "cart.setBuyer", updated.Error);
        }

        messages.Add(UcpMessage.Error("invalid_buyer", "The store did not accept these buyer details.", UcpSeverity.Recoverable, "$.buyer"));
        return cart;
    }

    /// <summary>
    /// Replaces the cart's discount codes. When the platform refuses the set, the codes are tried one at a time
    /// so the valid ones still apply and each invalid one gets its own warning.
    /// </summary>
    public async Task<Result<CanonicalCart>> SetDiscountCodesAsync(
        ICartPort port, CanonicalCart cart, IReadOnlyList<string> codes, ICollection<UcpMessage> messages, CancellationToken cancellationToken)
    {
        string[] applied = [.. (cart.Discounts ?? []).Select(d => d.Code)];
        if (codes.Count == applied.Length && codes.All(c => applied.Contains(c, StringComparer.OrdinalIgnoreCase)))
        {
            return cart;
        }

        var all = await port.ApplyDiscountCodesAsync(new ApplyDiscountCodesInput(cart.Ref, codes), cancellationToken);
        if (all.IsSuccess || codes.Count == 0)
        {
            return all.IsSuccess ? all : PlatformFailures.Unavailable(logger, "cart.applyDiscountCodes", all.Error);
        }

        if (!PlatformFailures.IsRefusal(all.Error))
        {
            return PlatformFailures.Unavailable(logger, "cart.applyDiscountCodes", all.Error);
        }

        List<string> accepted = [];
        var current = cart;
        for (var i = 0; i < codes.Count; i++)
        {
            var attempt = await port.ApplyDiscountCodesAsync(new ApplyDiscountCodesInput(cart.Ref, [.. accepted, codes[i]]), cancellationToken);
            if (attempt.IsSuccess)
            {
                accepted.Add(codes[i]);
                current = attempt.Value;
            }
            else if (PlatformFailures.IsRefusal(attempt.Error))
            {
                messages.Add(UcpMessage.Warning(UcpErrorCodes.DiscountCodeInvalid, $"The discount code {codes[i]} cannot be applied.", $"$.discounts.codes[{i}]"));
            }
            else
            {
                return PlatformFailures.Unavailable(logger, "cart.applyDiscountCodes", attempt.Error);
            }
        }

        if (accepted.Count == 0 && applied.Length > 0)
        {
            var cleared = await port.ApplyDiscountCodesAsync(new ApplyDiscountCodesInput(cart.Ref, []), cancellationToken);
            return cleared.IsSuccess ? cleared : PlatformFailures.Unavailable(logger, "cart.applyDiscountCodes", cleared.Error);
        }

        return current;
    }

    /// <summary>Trimmed, without blanks or repeats; too many codes is a malformed request.</summary>
    public static Result<IReadOnlyList<string>> NormalizeCodes(IReadOnlyList<string>? codes, int max)
    {
        string[] normalized = [.. (codes ?? []).Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim()).Distinct(StringComparer.OrdinalIgnoreCase)];
        return normalized.Length > max || normalized.Any(c => c.Length > 100)
            ? UcpErrors.InvalidRequest($"Send at most {max} discount codes of at most 100 characters.")
            : normalized;
    }
}
