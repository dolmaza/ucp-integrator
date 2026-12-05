using UcpIntegrator.Application.SigningKeys.Dtos;

namespace UcpIntegrator.Application.Abstractions.Security;

public interface ISigningKeyReadService
{
    /// <summary>Every key, newest first.</summary>
    Task<IReadOnlyList<SigningKeyDto>> ListAsync(CancellationToken cancellationToken);
}
