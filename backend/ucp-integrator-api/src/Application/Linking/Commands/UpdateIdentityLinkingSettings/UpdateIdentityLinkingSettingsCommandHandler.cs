using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Persistence;
using UcpIntegrator.Application.Linking.Dtos;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Linking;

namespace UcpIntegrator.Application.Linking.Commands.UpdateIdentityLinkingSettings;

internal sealed class UpdateIdentityLinkingSettingsCommandHandler(
    IIdentityLinkingSettingsRepository repository, IUnitOfWork unitOfWork, IdentityLinkingSettingsView view, TimeProvider clock)
    : ICommandHandler<UpdateIdentityLinkingSettingsCommand, IdentityLinkingSettingsDto>
{
    public async Task<Result<IdentityLinkingSettingsDto>> HandleAsync(UpdateIdentityLinkingSettingsCommand command, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var settings = await repository.GetAsync(cancellationToken);
        if (settings is null)
        {
            if (command.Revision != 0)
            {
                return IdentityLinkingErrors.StaleSettings;
            }

            settings = IdentityLinkingSettings.Create(now);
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

        var (otp, tokens) = (command.Otp, command.Tokens);
        var updated = settings.Update(
            command.Enabled,
            command.SmsSender,
            command.EmailSender,
            new OtpPolicy(otp.CodeLength, otp.CodeLifetimeSeconds, otp.MaxCodeAttempts, otp.ResendCooldownSeconds, otp.MaxCodesPerPhonePerHour),
            new TokenPolicy(tokens.AccessTokenLifetimeMinutes, tokens.RefreshTokenLifetimeDays),
            command.NotifySavedCardCharges,
            now,
            // Left out by an older client: what is saved stays.
            new SmsLimits(command.MaxSmsPerHour ?? settings.MaxSmsPerHour, command.AllowedCountryCodes ?? settings.AllowedCountryCodes));
        if (updated.IsFailure)
        {
            return updated.Error;
        }

        var saved = await unitOfWork.SaveChangesAsync(IdentityLinkingErrors.StaleSettings, cancellationToken);
        return saved.IsFailure ? saved.Error : await view.RenderAsync(settings, saved: true, cancellationToken);
    }
}
