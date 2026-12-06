namespace UcpIntegrator.Domain.Linking;

public interface IAuthorizationRequestRepository
{
    Task<AuthorizationRequest?> GetAsync(AuthorizationRequestId id, CancellationToken cancellationToken);

    /// <summary>The request an authorization code was issued for, by the code's hash.</summary>
    Task<AuthorizationRequest?> FindByCodeHashAsync(string codeHash, CancellationToken cancellationToken);

    /// <summary>Drops unsaved changes to <paramref name="request"/> and reads it again, after a save lost a race.</summary>
    Task ReloadAsync(AuthorizationRequest request, CancellationToken cancellationToken);

    void Add(AuthorizationRequest request);
}
