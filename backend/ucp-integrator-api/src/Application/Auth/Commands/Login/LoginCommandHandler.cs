using UcpIntegrator.Application.Abstractions.Identity;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Auth.Dtos;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Auth.Commands.Login;

internal sealed class LoginCommandHandler(IIdentityService identity, SessionIssuer sessions)
    : ICommandHandler<LoginCommand, AuthSessionDto>
{
    public async Task<Result<AuthSessionDto>> HandleAsync(LoginCommand command, CancellationToken cancellationToken)
    {
        var authenticated = await identity.AuthenticateAsync(command.Email, command.Password, command.Code, cancellationToken);
        if (authenticated.IsFailure)
        {
            return authenticated.Error;
        }

        return await sessions.IssueAsync(authenticated.Value, familyId: Guid.CreateVersion7(), cancellationToken);
    }
}
