using UcpIntegrator.Application.Abstractions.Identity;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Auth.Dtos;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Auth.Commands.ChangePassword;

/// <summary>
/// Changes the caller's password, ends every other session (all refresh families) and starts a fresh one,
/// so the new access token no longer carries the forced-change marker.
/// </summary>
internal sealed class ChangePasswordCommandHandler(
    ICurrentUser currentUser,
    IIdentityService identity,
    IRefreshTokenStore refreshTokens,
    SessionIssuer sessions) : ICommandHandler<ChangePasswordCommand, AuthSessionDto>
{
    public async Task<Result<AuthSessionDto>> HandleAsync(ChangePasswordCommand command, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
        {
            return AuthErrors.NotAuthenticated;
        }

        var changed = await identity.ChangePasswordAsync(userId, command.CurrentPassword, command.NewPassword, cancellationToken);
        if (changed.IsFailure)
        {
            return changed.Error;
        }

        await refreshTokens.RevokeAllForUserAsync(userId, cancellationToken);
        return await sessions.IssueAsync(changed.Value, familyId: Guid.CreateVersion7(), cancellationToken);
    }
}
