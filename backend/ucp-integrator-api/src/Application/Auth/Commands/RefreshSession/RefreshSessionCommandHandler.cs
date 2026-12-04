using Microsoft.Extensions.Logging;
using UcpIntegrator.Application.Abstractions.Identity;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Auth.Dtos;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Auth.Commands.RefreshSession;

internal sealed partial class RefreshSessionCommandHandler(
    IRefreshTokenStore refreshTokens,
    IIdentityService identity,
    SessionIssuer sessions,
    ILogger<RefreshSessionCommandHandler> logger) : ICommandHandler<RefreshSessionCommand, AuthSessionDto>
{
    public async Task<Result<AuthSessionDto>> HandleAsync(RefreshSessionCommand command, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(command.RefreshToken))
        {
            return AuthErrors.InvalidRefreshToken;
        }

        var redemption = await refreshTokens.RedeemAsync(command.RefreshToken, cancellationToken);

        switch (redemption)
        {
            case RefreshTokenRedemption.Redeemed(var userId, var familyId):
                return await identity.FindByIdAsync(userId, cancellationToken) is { } account
                    ? await sessions.IssueAsync(account, familyId, cancellationToken)
                    : AuthErrors.InvalidRefreshToken;

            case RefreshTokenRedemption.Reused(var userId, var familyId):
                LogReuseDetected(logger, userId, familyId);
                await refreshTokens.RevokeFamilyAsync(familyId, cancellationToken);
                return AuthErrors.InvalidRefreshToken;

            default:
                return AuthErrors.InvalidRefreshToken;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "Refresh token reuse detected for user {UserId}; revoking session family {FamilyId}")]
    private static partial void LogReuseDetected(ILogger logger, Guid userId, Guid familyId);
}
