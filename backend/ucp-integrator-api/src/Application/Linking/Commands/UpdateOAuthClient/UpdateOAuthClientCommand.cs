namespace UcpIntegrator.Application.Linking.Commands.UpdateOAuthClient;

/// <param name="Revision">The revision the edit was based on.</param>
/// <param name="Disabled">Disable the client: nobody can link through it and its tokens stop working.</param>
public sealed record UpdateOAuthClientCommand(Guid Id, int Revision, string Name, IReadOnlyList<string> RedirectUris, bool Disabled);
