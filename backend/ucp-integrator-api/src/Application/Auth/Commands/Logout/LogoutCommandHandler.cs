using UcpIntegrator.Application.Abstractions.Identity;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Auth.Commands.Logout;

internal sealed class LogoutCommandHandler(IRefreshTokenStore refreshTokens) : ICommandHandler<LogoutCommand>
{
    public async Task<Result> HandleAsync(LogoutCommand command, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(command.RefreshToken))
        {
            await refreshTokens.RevokeFamilyOfAsync(command.RefreshToken, cancellationToken);
        }

        return Result.Success();
    }
}
