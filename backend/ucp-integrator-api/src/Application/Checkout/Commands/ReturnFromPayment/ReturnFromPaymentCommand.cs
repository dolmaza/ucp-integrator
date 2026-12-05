namespace UcpIntegrator.Application.Checkout.Commands.ReturnFromPayment;

/// <summary>The buyer came back from the platform's payment page for checkout <paramref name="Id"/>.</summary>
public sealed record ReturnFromPaymentCommand(string Id);
