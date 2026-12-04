using UcpIntegrator.Application.Abstractions.Identity;
using UcpIntegrator.Application.Auth.Dtos;

namespace UcpIntegrator.Application.Auth;

internal sealed class SessionIssuer(IAccessTokenIssuer accessTokens, IRefreshTokenStore refreshTokens)
{
    public async Task<AuthSessionDto> IssueAsync(AdminAccount account, Guid familyId, CancellationToken cancellationToken)
    {
        var refresh = await refreshTokens.IssueAsync(account.Id, familyId, cancellationToken);
        return new AuthSessionDto(accessTokens.Issue(account), refresh, AdminProfileDto.From(account));
    }
}
