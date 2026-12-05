using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Payments.Dtos;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Payments;

namespace UcpIntegrator.Application.Payments.Queries.GetPaymentSettings;

internal sealed class GetPaymentSettingsQueryHandler(IPaymentSettingsRepository repository, PaymentSettingsView view)
    : IQueryHandler<GetPaymentSettingsQuery, PaymentSettingsDto>
{
    public async Task<Result<PaymentSettingsDto>> HandleAsync(GetPaymentSettingsQuery query, CancellationToken cancellationToken) =>
        await repository.GetAsync(cancellationToken) is { } saved
            ? await view.RenderAsync(saved, saved: true, cancellationToken)
            : await view.RenderAsync(PaymentSettings.Defaults(), saved: false, cancellationToken);
}
