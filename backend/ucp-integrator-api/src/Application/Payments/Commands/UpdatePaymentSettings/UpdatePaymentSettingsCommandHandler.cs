using UcpIntegrator.Application.Abstractions.Identity;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Persistence;
using UcpIntegrator.Application.Payments.Dtos;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Payments;

namespace UcpIntegrator.Application.Payments.Commands.UpdatePaymentSettings;

internal sealed class UpdatePaymentSettingsCommandHandler(
    IPaymentSettingsRepository repository, IUnitOfWork unitOfWork, ICurrentUser currentUser, PaymentSettingsView view, TimeProvider clock)
    : ICommandHandler<UpdatePaymentSettingsCommand, PaymentSettingsDto>
{
    public async Task<Result<PaymentSettingsDto>> HandleAsync(UpdatePaymentSettingsCommand command, CancellationToken cancellationToken)
    {
        WalletHandler? wallet = null;
        if (command.Wallet is { } input)
        {
            var created = WalletHandler.Create(input.Name, input.Version, input.SpecUrl, input.SchemaUrl, input.ConfigJson);
            if (created.IsFailure)
            {
                return created.Error;
            }

            wallet = created.Value;
        }

        var now = clock.GetUtcNow();
        var settings = await repository.GetAsync(cancellationToken);
        if (settings is null)
        {
            if (command.Revision != 0)
            {
                return PaymentSettingsErrors.StaleRevision;
            }

            settings = PaymentSettings.Create(now);
            repository.Add(settings);
        }
        else
        {
            var current = settings.EnsureRevision(command.Revision);
            if (current.IsFailure)
            {
                return current.Error;
            }
        }

        var savedCard = command.SavedCard;
        var updated = settings.Update(
            command.HostedPageEnabled,
            command.CashOnDeliveryEnabled,
            command.WalletEnabled,
            wallet ?? settings.Wallet,
            new SavedCardPolicy(savedCard.Enabled, savedCard.MaxPerOrderMinor, savedCard.MaxPerDayMinor, savedCard.Categories ?? []),
            command.AcceptLiability,
            currentUser.Id?.ToString() ?? "unknown",
            now,
            command.MandatePaths);
        if (updated.IsFailure)
        {
            return updated.Error;
        }

        var saved = await unitOfWork.SaveChangesAsync(PaymentSettingsErrors.StaleRevision, cancellationToken);
        return saved.IsFailure ? saved.Error : await view.RenderAsync(settings, saved: true, cancellationToken);
    }
}
