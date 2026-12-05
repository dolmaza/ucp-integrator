namespace UcpIntegrator.Application.Abstractions.Commerce.Inputs;

/// <param name="Phone">E.164, e.g. <c>+995555123456</c>.</param>
public sealed record FindCustomerByPhoneInput(string Phone);
