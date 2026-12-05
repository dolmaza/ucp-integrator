using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Settings;
using UcpIntegrator.Application.Store.Dtos;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Store.Queries.GetStoreSettings;

internal sealed class GetStoreSettingsQueryHandler(ISettingsReadService settings) : IQueryHandler<GetStoreSettingsQuery, StoreSettingsDto>
{
    public async Task<Result<StoreSettingsDto>> HandleAsync(GetStoreSettingsQuery query, CancellationToken cancellationToken) =>
        await settings.GetStoreSettingsAsync(cancellationToken) ?? StoreSettingsDto.Defaults;
}
