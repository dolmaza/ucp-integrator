using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Persistence;
using UcpIntegrator.Application.Store.Dtos;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Store;

namespace UcpIntegrator.Application.Store.Commands.UpdateStoreSettings;

internal sealed class UpdateStoreSettingsCommandHandler(IStoreSettingsRepository repository, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<UpdateStoreSettingsCommand, StoreSettingsDto>
{
    public async Task<Result<StoreSettingsDto>> HandleAsync(UpdateStoreSettingsCommand command, CancellationToken cancellationToken)
    {
        var profile = new StoreProfile(command.Name, command.Currency, command.StorefrontUrl, command.TermsUrl, command.PrivacyUrl);
        var fields = command.BuyerFields.ToDomain();
        var now = clock.GetUtcNow();

        StoreSettings settings;
        if (await repository.GetAsync(cancellationToken) is { } existing)
        {
            var current = existing.EnsureRevision(command.Revision);
            var updated = current.IsSuccess ? existing.Update(profile, fields, now) : current;
            if (updated.IsFailure)
            {
                return updated.Error;
            }

            settings = existing;
        }
        else
        {
            if (command.Revision != 0)
            {
                return StoreSettingsErrors.StaleRevision;
            }

            var created = StoreSettings.Create(profile, fields, now);
            if (created.IsFailure)
            {
                return created.Error;
            }

            settings = created.Value;
            repository.Add(settings);
        }

        var saved = await unitOfWork.SaveChangesAsync(StoreSettingsErrors.StaleRevision, cancellationToken);
        return saved.IsSuccess ? StoreSettingsDto.From(settings) : saved.Error;
    }
}
