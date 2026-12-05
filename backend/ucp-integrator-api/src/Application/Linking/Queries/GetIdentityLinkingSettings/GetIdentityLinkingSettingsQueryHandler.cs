using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Linking.Dtos;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Linking;

namespace UcpIntegrator.Application.Linking.Queries.GetIdentityLinkingSettings;

internal sealed class GetIdentityLinkingSettingsQueryHandler(IIdentityLinkingSettingsRepository repository, IdentityLinkingSettingsView view)
    : IQueryHandler<GetIdentityLinkingSettingsQuery, IdentityLinkingSettingsDto>
{
    public async Task<Result<IdentityLinkingSettingsDto>> HandleAsync(GetIdentityLinkingSettingsQuery query, CancellationToken cancellationToken) =>
        await repository.GetAsync(cancellationToken) is { } saved
            ? await view.RenderAsync(saved, saved: true, cancellationToken)
            : await view.RenderAsync(IdentityLinkingSettings.Defaults(), saved: false, cancellationToken);
}
