namespace UcpIntegrator.Infrastructure.Sms;

public sealed class SmsOptions
{
    public const string SectionName = "Sms";

    public const string Brevo = "Brevo";

    /// <summary>Writes texts to the log instead of sending them. Honoured only in Development.</summary>
    public const string Log = "Log";

    public string Provider { get; init; } = Brevo;

    public Uri BrevoBaseUrl { get; init; } = new("https://api.brevo.com");

    /// <summary>The vault secret holding the Brevo API key (ADR-0008); set it from the console.</summary>
    public string ApiKeySecretName { get; init; } = "brevo-api-key";

    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(10);
}
