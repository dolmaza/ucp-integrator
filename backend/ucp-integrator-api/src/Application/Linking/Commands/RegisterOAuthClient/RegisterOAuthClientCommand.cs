using UcpIntegrator.Application.Abstractions.Monitoring;

namespace UcpIntegrator.Application.Linking.Commands.RegisterOAuthClient;

/// <param name="AgentId">The agent in the registry whose requests may use this client's tokens.</param>
/// <param name="Confidential">The client keeps a secret (a server); a public one (an on-device agent) relies on PKCE alone.</param>
public sealed record RegisterOAuthClientCommand(Guid AgentId, string Name, IReadOnlyList<string> RedirectUris, bool Confidential) : IAdminAction
{
    public AdminActionDescription Describe() => AdminActionDescription.Of("oauth_client.register", AgentId, ("name", Name), ("redirectUris", RedirectUris), ("confidential", Confidential));
}
