using UcpIntegrator.Domain.Payments;

namespace UcpIntegrator.Application.Payments;

/// <summary>The payment settings in force for this request: the saved ones, or the defaults before an Admin saved any.</summary>
public sealed class PaymentSettingsProvider(IPaymentSettingsRepository repository)
{
    private PaymentSettings? _current;

    public async Task<PaymentSettings> CurrentAsync(CancellationToken cancellationToken) =>
        _current ??= await repository.GetAsync(cancellationToken) ?? PaymentSettings.Defaults();
}
