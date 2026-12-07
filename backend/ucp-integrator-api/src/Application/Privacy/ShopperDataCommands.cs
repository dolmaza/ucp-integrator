using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Monitoring;
using UcpIntegrator.Application.Abstractions.Privacy;
using UcpIntegrator.Application.Linking;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Privacy;

/// <summary>Everything held for one shopper, for an access request. Logged with the phone masked.</summary>
public sealed record ExportShopperDataCommand(string? Phone, string? CustomerRef) : IAdminAction
{
    public AdminActionDescription Describe() => ShopperSubjects.Describe("shopper_data.export", Phone, CustomerRef);
}

/// <summary>Removes everything held for one shopper, for an erasure request. Logged with the phone masked.</summary>
public sealed record EraseShopperDataCommand(string? Phone, string? CustomerRef) : IAdminAction
{
    public AdminActionDescription Describe() => ShopperSubjects.Describe("shopper_data.erase", Phone, CustomerRef);
}

public static class ShopperDataErrors
{
    public static readonly Error SubjectRequired =
        Error.Validation("ShopperData.SubjectRequired", "Give the shopper's phone number, their customer reference at the store, or both.");

    public static readonly Error InvalidPhone =
        Error.Validation("ShopperData.InvalidPhone", "That is not a phone number. Use the international form, e.g. +995555123456.");

    public static readonly Error NothingHeld =
        Error.NotFound("ShopperData.NothingHeld", "Nothing is held for that phone number or customer reference.");
}

internal static class ShopperSubjects
{
    public static Result<ShopperSubject> Parse(string? phone, string? customerRef)
    {
        customerRef = string.IsNullOrWhiteSpace(customerRef) ? null : customerRef.Trim();
        string? normalized = null;
        if (!string.IsNullOrWhiteSpace(phone))
        {
            normalized = PhoneNumbers.Normalize(phone);
            if (normalized is null)
            {
                return ShopperDataErrors.InvalidPhone;
            }
        }

        return normalized is null && customerRef is null ? ShopperDataErrors.SubjectRequired : new ShopperSubject(normalized, customerRef);
    }

    /// <summary>The log names the shopper without holding their number: the customer reference, or the phone masked.</summary>
    public static AdminActionDescription Describe(string action, string? phone, string? customerRef)
    {
        var masked = PhoneNumbers.Normalize(phone) is { } e164 ? PhoneNumbers.Mask(e164) : null;
        return AdminActionDescription.Of(
            action, string.IsNullOrWhiteSpace(customerRef) ? masked : customerRef.Trim(), ("phone", masked), ("byCustomerRef", !string.IsNullOrWhiteSpace(customerRef)));
    }
}

internal sealed class ExportShopperDataCommandHandler(IShopperData shoppers) : ICommandHandler<ExportShopperDataCommand, ShopperDataExport>
{
    public async Task<Result<ShopperDataExport>> HandleAsync(ExportShopperDataCommand command, CancellationToken cancellationToken)
    {
        var subject = ShopperSubjects.Parse(command.Phone, command.CustomerRef);
        if (subject.IsFailure)
        {
            return subject.Error;
        }

        var export = await shoppers.ExportAsync(subject.Value, cancellationToken);
        return export.IsEmpty ? ShopperDataErrors.NothingHeld : export;
    }
}

internal sealed class EraseShopperDataCommandHandler(IShopperData shoppers, TimeProvider clock) : ICommandHandler<EraseShopperDataCommand, ShopperErasure>
{
    public async Task<Result<ShopperErasure>> HandleAsync(EraseShopperDataCommand command, CancellationToken cancellationToken)
    {
        var subject = ShopperSubjects.Parse(command.Phone, command.CustomerRef);
        if (subject.IsFailure)
        {
            return subject.Error;
        }

        var erased = await shoppers.EraseAsync(subject.Value, clock.GetUtcNow(), cancellationToken);
        return erased.IsEmpty && erased.ChargesKeptForTheDailyLimit == 0 ? ShopperDataErrors.NothingHeld : erased;
    }
}
