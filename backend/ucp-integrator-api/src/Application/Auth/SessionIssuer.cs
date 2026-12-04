using UcpIntegrator.Application.Abstractions.Identity;
using UcpIntegrator.Application.Auth.Dtos;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Auth;

internal sealed class SessionIssuer(IAccessTokenIssuer accessTokens, IRefreshTokenStore refreshTokens)
{
    public async Task<Result<AuthSessionDto>> IssueAsync(AdminAccount account, Guid familyId, CancellationToken cancellationToken)
    {
        // Null means the family was revoked (reuse detected or signed out) while this rotation was in flight.
        if (await refreshTokens.IssueAsync(account.Id, familyId, cancellationToken) is not { } refresh)
        {
            return AuthErrors.InvalidRefreshToken;
        }

        return new AuthSessionDto(accessTokens.Issue(account), refresh, AdminProfileDto.From(account));
    }
}
