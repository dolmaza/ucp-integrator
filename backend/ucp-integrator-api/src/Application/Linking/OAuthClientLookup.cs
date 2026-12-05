using UcpIntegrator.Application.Abstractions.Linking;
using UcpIntegrator.Application.Linking.Dtos;
using UcpIntegrator.Domain.Linking;

namespace UcpIntegrator.Application.Linking;

/// <summary>One client as the console shows it.</summary>
internal sealed class OAuthClientLookup(IIdentityLinkReadService reads)
{
    public async Task<OAuthClientDto?> GetAsync(OAuthClientId id, CancellationToken cancellationToken) =>
        (await reads.ListClientsAsync(cancellationToken)).Where(c => c.Id == id.Value).Select(OAuthClientDto.From).FirstOrDefault();
}
