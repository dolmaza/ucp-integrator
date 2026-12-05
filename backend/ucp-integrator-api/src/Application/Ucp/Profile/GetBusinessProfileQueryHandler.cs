using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Abstractions.Commerce;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Security;
using UcpIntegrator.Application.Linking;
using UcpIntegrator.Application.Payments;
using UcpIntegrator.Application.Ucp.Models.Profile;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Ucp.Profile;

internal sealed class GetBusinessProfileQueryHandler(
    IActiveConnector connector, ISigningKeyReadService signingKeys, PaymentSettingsProvider payments, IdentityLinkingReadiness linking,
    IOptions<UcpOptions> options, TimeProvider clock)
    : IQueryHandler<GetBusinessProfileQuery, BusinessProfileDocument>
{
    public async Task<Result<BusinessProfileDocument>> HandleAsync(GetBusinessProfileQuery query, CancellationToken cancellationToken)
    {
        var ports = await connector.GetAsync(cancellationToken);
        var origin = string.IsNullOrWhiteSpace(options.Value.PublicBaseUrl) ? query.RequestOrigin : options.Value.PublicBaseUrl;
        var now = clock.GetUtcNow();
        var keys = await signingKeys.ListAsync(cancellationToken);
        var handlers = PaymentHandlers.Offered(ports?.Manifest, await payments.CurrentAsync(cancellationToken));
        var linkingActive = (await linking.StatusAsync(cancellationToken)).Active;
        return BusinessProfileBuilder.Build(origin, ports?.Manifest, keys.Where(k => k.IsPublishedAt(now)), handlers, linkingActive);
    }
}
