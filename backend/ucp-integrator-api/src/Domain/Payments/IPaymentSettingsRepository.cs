namespace UcpIntegrator.Domain.Payments;

/// <summary>Single-tenant: the deployment has at most one payment settings record.</summary>
public interface IPaymentSettingsRepository
{
    Task<PaymentSettings?> GetAsync(CancellationToken cancellationToken);

    void Add(PaymentSettings settings);
}
