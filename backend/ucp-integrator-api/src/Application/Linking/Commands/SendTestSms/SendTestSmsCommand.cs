using UcpIntegrator.Application.Abstractions.Monitoring;

namespace UcpIntegrator.Application.Linking.Commands.SendTestSms;

/// <param name="Phone">Where to send it, with the country code (a bare Georgian mobile number is accepted).</param>
/// <param name="Locale">en or ka.</param>
public sealed record SendTestSmsCommand(string Phone, string? Locale) : IAdminAction
{
    public AdminActionDescription Describe() => AdminActionDescription.Of("identity_linking.test_sms");
}
