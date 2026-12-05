using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Abstractions.Commerce;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Ucp.Models.Profile;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Ucp.Profile;

internal sealed class GetBusinessProfileQueryHandler(IActiveConnector connector, IOptions<UcpOptions> options)
    : IQueryHandler<GetBusinessProfileQuery, BusinessProfileDocument>
{
    public async Task<Result<BusinessProfileDocument>> HandleAsync(GetBusinessProfileQuery query, CancellationToken cancellationToken)
    {
        var ports = await connector.GetAsync(cancellationToken);
        var origin = string.IsNullOrWhiteSpace(options.Value.PublicBaseUrl) ? query.RequestOrigin : options.Value.PublicBaseUrl;
        return BusinessProfileBuilder.Build(origin, ports?.Manifest);
    }
}
