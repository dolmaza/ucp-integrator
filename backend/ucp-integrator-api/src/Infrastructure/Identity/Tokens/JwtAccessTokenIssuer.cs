using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using UcpIntegrator.Application.Abstractions.Identity;

namespace UcpIntegrator.Infrastructure.Identity.Tokens;

internal sealed class JwtAccessTokenIssuer(IOptions<JwtOptions> options, JwtSigningKey signingKey, TimeProvider clock)
    : IAccessTokenIssuer
{
    private readonly JsonWebTokenHandler _handler = new();

    public IssuedToken Issue(AdminAccount account)
    {
        var now = clock.GetUtcNow();
        var expiresAt = now + options.Value.AccessTokenLifetime;

        var claims = new Dictionary<string, object>
        {
            [AdminClaims.Subject] = account.Id.ToString(),
            [JwtRegisteredClaimNames.Jti] = Guid.CreateVersion7().ToString(),
            [AdminClaims.Role] = account.Roles.ToArray(),
        };
        if (account.MustChangePassword)
        {
            claims[AdminClaims.PasswordChangeRequired] = true;
        }

        var token = _handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = options.Value.Issuer,
            Audience = options.Value.Audience,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expiresAt.UtcDateTime,
            Claims = claims,
            SigningCredentials = new SigningCredentials(signingKey.SecurityKey, SecurityAlgorithms.EcdsaSha256),
        });

        return new IssuedToken(token, expiresAt);
    }
}
