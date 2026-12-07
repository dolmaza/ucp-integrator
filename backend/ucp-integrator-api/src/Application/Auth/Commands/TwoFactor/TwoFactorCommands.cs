using FluentValidation;
using UcpIntegrator.Application.Abstractions.Identity;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Monitoring;
using UcpIntegrator.Application.Auth.Dtos;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Auth.Commands.TwoFactor;

/// <summary>Starts setting up two-step sign-in for the caller: a new authenticator key, not yet in force.</summary>
public sealed record BeginTwoFactorSetupCommand : IAdminAction
{
    public AdminActionDescription Describe() => AdminActionDescription.Of("admin.two_factor.setup");
}

/// <summary>Turns two-step sign-in on, once the caller proves their authenticator app has the key.</summary>
public sealed record EnableTwoFactorCommand(string Code) : IAdminAction
{
    public AdminActionDescription Describe() => AdminActionDescription.Of("admin.two_factor.enable");
}

/// <summary>Turns two-step sign-in off. Needs the password again: a borrowed session must not be enough.</summary>
public sealed record DisableTwoFactorCommand(string Password) : IAdminAction
{
    public AdminActionDescription Describe() => AdminActionDescription.Of("admin.two_factor.disable");
}

/// <param name="RecoveryCodes">Shown once. Each signs the admin in one time when the authenticator is not at hand.</param>
/// <param name="Session">A fresh session: every other one was ended.</param>
public sealed record TwoFactorEnabledDto(IReadOnlyList<string> RecoveryCodes, AuthSessionDto Session);

internal sealed class EnableTwoFactorCommandValidator : AbstractValidator<EnableTwoFactorCommand>
{
    public EnableTwoFactorCommandValidator() => RuleFor(c => c.Code).NotEmpty().MaximumLength(16);
}

internal sealed class DisableTwoFactorCommandValidator : AbstractValidator<DisableTwoFactorCommand>
{
    public DisableTwoFactorCommandValidator() => RuleFor(c => c.Password).NotEmpty().MaximumLength(256);
}

internal sealed class BeginTwoFactorSetupCommandHandler(ICurrentUser currentUser, IIdentityService identity)
    : ICommandHandler<BeginTwoFactorSetupCommand, TwoFactorSetup>
{
    public async Task<Result<TwoFactorSetup>> HandleAsync(BeginTwoFactorSetupCommand command, CancellationToken cancellationToken) =>
        currentUser.Id is { } userId ? await identity.BeginTwoFactorSetupAsync(userId, cancellationToken) : AuthErrors.NotAuthenticated;
}

/// <summary>
/// Turns two-step sign-in on and ends every other session, as a password change does: a session someone else
/// already holds must not outlive the moment the account is locked down.
/// </summary>
internal sealed class EnableTwoFactorCommandHandler(
    ICurrentUser currentUser, IIdentityService identity, IRefreshTokenStore refreshTokens, SessionIssuer sessions)
    : ICommandHandler<EnableTwoFactorCommand, TwoFactorEnabledDto>
{
    public async Task<Result<TwoFactorEnabledDto>> HandleAsync(EnableTwoFactorCommand command, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
        {
            return AuthErrors.NotAuthenticated;
        }

        var enabled = await identity.EnableTwoFactorAsync(userId, command.Code, cancellationToken);
        if (enabled.IsFailure)
        {
            return enabled.Error;
        }

        await refreshTokens.RevokeAllForUserAsync(userId, cancellationToken);
        var session = await sessions.IssueAsync(enabled.Value.Account, familyId: Guid.CreateVersion7(), cancellationToken);
        return session.IsFailure ? session.Error : new TwoFactorEnabledDto(enabled.Value.RecoveryCodes, session.Value);
    }
}

internal sealed class DisableTwoFactorCommandHandler(ICurrentUser currentUser, IIdentityService identity)
    : ICommandHandler<DisableTwoFactorCommand, AdminProfileDto>
{
    public async Task<Result<AdminProfileDto>> HandleAsync(DisableTwoFactorCommand command, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
        {
            return AuthErrors.NotAuthenticated;
        }

        var disabled = await identity.DisableTwoFactorAsync(userId, command.Password, cancellationToken);
        return disabled.IsFailure ? disabled.Error : AdminProfileDto.From(disabled.Value);
    }
}
