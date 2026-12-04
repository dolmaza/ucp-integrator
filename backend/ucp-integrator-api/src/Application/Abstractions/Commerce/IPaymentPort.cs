using UcpIntegrator.Application.Abstractions.Commerce.Inputs;
using UcpIntegrator.Application.Abstractions.Commerce.Models;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Abstractions.Commerce;

/// <summary>The platform performs the payment through its own PSP plugins (ADR-0005).</summary>
public interface IPaymentPort
{
    Task<Result<PaymentOutcome>> PayAsync(PayInput input, CancellationToken cancellationToken);

    Task<Result<PaymentOutcome>> PayWithSavedTokenAsync(PayWithSavedTokenInput input, CancellationToken cancellationToken);
}
