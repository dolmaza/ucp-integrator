namespace UcpIntegrator.Infrastructure.Connectors.Declarative.Auth;

/// <summary>Collects every credential a call used, in every form it was sent, and masks them in traces.</summary>
internal sealed class SecretRedactor
{
    public const string Mask = "••••";

    private const int ShortestRedacted = 4;

    private readonly HashSet<string> _values = new(StringComparer.Ordinal);

    public void Add(string? value)
    {
        if (value is { Length: >= ShortestRedacted })
        {
            _values.Add(value);
            _values.Add(Uri.EscapeDataString(value));
        }
    }

    public string Redact(string text) =>
        _values.OrderByDescending(v => v.Length).Aggregate(text, (current, secret) => current.Replace(secret, Mask, StringComparison.Ordinal));
}
