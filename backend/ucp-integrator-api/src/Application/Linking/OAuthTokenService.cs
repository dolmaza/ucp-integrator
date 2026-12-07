using System.Text.Json;
using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Abstractions.Linking;
using UcpIntegrator.Application.Abstractions.Persistence;
using UcpIntegrator.Application.Ucp;
using UcpIntegrator.Domain.Agents;
using UcpIntegrator.Domain.Linking;

namespace UcpIntegrator.Application.Linking;

/// <summary>
/// The token and revocation endpoints (RFC 6749 §3.2, RFC 7009): authenticates the client, exchanges an authorization
/// code (with PKCE) or a refresh token for opaque tokens, and revokes them. A replayed code or refresh token revokes
/// the whole link, since one of the two holders is not the platform.
/// </summary>
public sealed class OAuthTokenService(
    IdentityLinkingReadiness readiness,
    IOAuthClientRepository clients,
    IAgentRepository agents,
    IAuthorizationRequestRepository requests,
    IIdentityLinkRepository links,
    IOAuthTokenStore tokens,
    ILinkingProtector protector,
    LinkEmailNotifier notifier,
    IOptions<UcpOptions> options,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    public async Task<TokenOutcome> ExchangeAsync(TokenRequest request, ClientCredentials credentials, CancellationToken cancellationToken)
    {
        var status = await readiness.StatusAsync(cancellationToken);
        if (!status.Active)
        {
            return OAuthError.TemporarilyUnavailable;
        }

        var client = await AuthenticateAsync(credentials, cancellationToken);
        if (client is null)
        {
            return OAuthError.InvalidClient;
        }

        if (await agents.GetAsync(client.AgentId, cancellationToken) is not { Status: AgentStatus.Allowed })
        {
            return OAuthError.UnauthorizedClient;
        }

        return request.GrantType switch
        {
            "authorization_code" => await ExchangeCodeAsync(client, request, status.Settings, cancellationToken),
            "refresh_token" => await RefreshAsync(client, request, status.Settings, cancellationToken),
            null or "" => OAuthError.InvalidRequest("grant_type is required."),
            _ => OAuthError.UnsupportedGrantType,
        };
    }

    /// <summary>RFC 7009 §2: the answer is the same whether or not the token was known.</summary>
    public async Task<OAuthError?> RevokeAsync(string? token, ClientCredentials credentials, CancellationToken cancellationToken)
    {
        var client = await AuthenticateAsync(credentials, cancellationToken);
        if (client is null)
        {
            return OAuthError.InvalidClient;
        }

        if (string.IsNullOrEmpty(token))
        {
            return OAuthError.InvalidRequest("token is required.");
        }

        if (await tokens.RevokeAsync(token, client.Id, cancellationToken) is { } linkId && await links.GetAsync(linkId, cancellationToken) is { } link)
        {
            link.Revoke("revoked_by_platform", clock.GetUtcNow());
            await unitOfWork.SaveChangesAsync(IdentityLinkingErrors.LinkNotFound, cancellationToken);
        }

        return null;
    }

    /// <summary>
    /// <c>none</c> for a public client (it holds no secret and relies on PKCE); <c>client_secret_basic</c> or
    /// <c>client_secret_post</c> for a confidential one.
    /// </summary>
    private async Task<OAuthClient?> AuthenticateAsync(ClientCredentials credentials, CancellationToken cancellationToken)
    {
        if (credentials.Conflicting || !OAuthClientId.TryParse(credentials.ClientId, out var id)
            || await clients.GetAsync(id, cancellationToken) is not { IsActive: true } client)
        {
            return null;
        }

        if (!client.Confidential)
        {
            return credentials.Secret is null ? client : null;
        }

        return credentials.Secret is { } secret && client.SecretHash is { } hash && LinkingCrypto.FixedTimeEquals(LinkingCrypto.Sha256Hex(secret), hash)
            ? client
            : null;
    }

    private async Task<TokenOutcome> ExchangeCodeAsync(OAuthClient client, TokenRequest request, IdentityLinkingSettings settings, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(request.Code) || string.IsNullOrEmpty(request.RedirectUri) || string.IsNullOrEmpty(request.CodeVerifier))
        {
            return OAuthError.InvalidRequest("code, redirect_uri and code_verifier are required.");
        }

        var authorization = await requests.FindByCodeHashAsync(LinkingCrypto.Sha256Hex(request.Code), cancellationToken);
        if (authorization is null || authorization.ClientId != client.Id)
        {
            return OAuthError.InvalidGrant("The authorization code is invalid or expired.");
        }

        // Who is asking is settled first: only the party that started this sign-in, which alone knows the verifier,
        // can exchange the code, and only that party's second exchange counts as a replay. Checked the other way
        // round, anyone who saw a spent code could end the shopper's link with it.
        if (!string.Equals(authorization.RedirectUri, request.RedirectUri, StringComparison.Ordinal))
        {
            return OAuthError.InvalidGrant("redirect_uri does not match the authorization request.");
        }

        if (!LinkingCrypto.VerifyPkce(request.CodeVerifier, authorization.CodeChallenge))
        {
            return OAuthError.InvalidGrant("code_verifier does not match the code challenge.");
        }

        var now = clock.GetUtcNow();
        if (authorization.Status == AuthorizationRequestStatus.Completed)
        {
            // Replayed: the code leaked, so what it was exchanged for is withdrawn too.
            authorization.Redeem(authorization.LinkId!.Value, now);
            await RevokeLinkAsync(authorization.LinkId!.Value, "code_replayed", now, cancellationToken);
            await unitOfWork.SaveChangesAsync(LinkingFlowErrors.CodeReused, cancellationToken);
            return OAuthError.InvalidGrant("The authorization code was already used.");
        }

        if (authorization.CustomerRef is not { } customerRef || authorization.SealedProfile is not { } sealedProfile
            || protector.OpenProfile(sealedProfile) is not { } profile)
        {
            return OAuthError.InvalidGrant("The authorization code is invalid or expired.");
        }

        var phoneHash = protector.HashPhone(profile.Phone);
        var masked = PhoneNumbers.Mask(profile.Phone);
        var link = await links.FindActiveAsync(client.Id, customerRef, cancellationToken);
        var isNew = link is null;
        link ??= IdentityLink.Create(authorization, customerRef, phoneHash, masked, sealedProfile, now);
        var redeemed = authorization.Redeem(link.Id, now);
        if (redeemed.IsFailure)
        {
            return OAuthError.InvalidGrant("The authorization code is invalid or expired.");
        }

        if (isNew)
        {
            links.Add(link);
        }
        else
        {
            // Linking again replaces the tokens of the earlier linking.
            link.Relink(authorization, phoneHash, masked, sealedProfile, now);
            await tokens.RevokeLinkTokensAsync(link.Id, cancellationToken);
        }

        var issued = await tokens.IssueAsync(link.Id, client.Id, link.Scopes, settings.AccessTokenLifetime, settings.RefreshTokenLifetime, cancellationToken);
        var saved = await unitOfWork.SaveChangesAsync(LinkingFlowErrors.CodeReused, cancellationToken);
        if (saved.IsFailure)
        {
            return OAuthError.InvalidGrant("The authorization code was already used.");
        }

        if (isNew)
        {
            // The account's owner hears of every new link, at the address the store holds for them. The exchange is
            // already saved: neither a failed notice nor a platform that hung up may keep the tokens from being answered.
            await notifier.LinkedAsync(profile.Email, link.Locale, client.Name, CancellationToken.None);
        }

        return Respond(issued, link.Scopes, now);
    }

    private async Task<TokenOutcome> RefreshAsync(OAuthClient client, TokenRequest request, IdentityLinkingSettings settings, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(request.RefreshToken))
        {
            return OAuthError.InvalidRequest("refresh_token is required.");
        }

        var now = clock.GetUtcNow();
        switch (await tokens.RedeemRefreshAsync(request.RefreshToken, client.Id, options.Value.RefreshRetryGrace, cancellationToken))
        {
            case RefreshRedemption.Retried retried:
                // The first answer was lost on the way: the same tokens again, and nothing new is issued.
                return await links.GetAsync(retried.LinkId, cancellationToken) is { IsActive: true }
                    && protector.Open(retried.SealedSuccessor, SuccessorPurpose) is { } json
                    && JsonSerializer.Deserialize<Successor>(json, Json) is { } first
                        ? Respond(first.Tokens, first.Scopes, now)
                        : OAuthError.InvalidGrant("The refresh token is invalid or expired.");
            case RefreshRedemption.Reused reused:
                await RevokeLinkAsync(reused.LinkId, "refresh_token_replayed", now, cancellationToken);
                await unitOfWork.SaveChangesAsync(IdentityLinkingErrors.LinkNotFound, cancellationToken);
                return OAuthError.InvalidGrant("The refresh token is invalid or expired.");
            case RefreshRedemption.Redeemed redeemed:
                if (await links.GetAsync(redeemed.LinkId, cancellationToken) is not { IsActive: true } link)
                {
                    return OAuthError.InvalidGrant("The refresh token is invalid or expired.");
                }

                IReadOnlyList<string> scopes = redeemed.Scopes;
                if (request.Scope is not null)
                {
                    // A refresh may narrow the scopes (RFC 6749 §6), never widen them.
                    var narrowed = LinkingScopes.Parse(request.Scope);
                    if (narrowed is null || narrowed.Count == 0 || narrowed.Any(s => !redeemed.Scopes.Contains(s)))
                    {
                        return OAuthError.InvalidScope;
                    }

                    scopes = narrowed;
                }

                var issued = await tokens.IssueAsync(link.Id, client.Id, scopes, settings.AccessTokenLifetime, settings.RefreshTokenLifetime, cancellationToken);

                // Kept sealed for the grace period, so a retry of this exchange gets this answer (UcpOptions.RefreshRetryGrace).
                // Consuming the old token, issuing the new pair and remembering it are saved together or not at all:
                // an exchange cut short leaves the old token good, never spent with nothing to show for it.
                await tokens.RememberSuccessorAsync(
                    redeemed.TokenId, protector.Seal(JsonSerializer.Serialize(new Successor(issued, [.. scopes]), Json), SuccessorPurpose),
                    cancellationToken);
                if ((await unitOfWork.SaveChangesAsync(IdentityLinkingErrors.LinkNotFound, cancellationToken)).IsFailure)
                {
                    return OAuthError.InvalidGrant("The refresh token is invalid or expired.");
                }

                return Respond(issued, scopes, now);
            default:
                return OAuthError.InvalidGrant("The refresh token is invalid or expired.");
        }
    }

    public const string SuccessorPurpose = "identity-link/rotation";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>What a refresh token was exchanged for.</summary>
    private sealed record Successor(IssuedTokenPair Tokens, string[] Scopes);

    private async Task RevokeLinkAsync(IdentityLinkId linkId, string reason, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await tokens.RevokeLinkTokensAsync(linkId, cancellationToken);
        if (await links.GetAsync(linkId, cancellationToken) is { } link)
        {
            link.Revoke(reason, now);
        }
    }

    private static TokenOutcome Respond(IssuedTokenPair issued, IReadOnlyList<string> scopes, DateTimeOffset now) =>
        new TokenResponse(issued.AccessToken, "Bearer", (int)(issued.AccessExpiresAt - now).TotalSeconds, issued.RefreshToken, LinkingScopes.Join(scopes));
}
