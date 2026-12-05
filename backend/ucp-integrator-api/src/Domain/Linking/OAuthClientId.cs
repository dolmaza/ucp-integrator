namespace UcpIntegrator.Domain.Linking;

/// <summary>An OAuth client; its value is the <c>client_id</c> on the wire.</summary>
public readonly record struct OAuthClientId(Guid Value)
{
    public static OAuthClientId New() => new(Guid.CreateVersion7());

    public static bool TryParse(string? value, out OAuthClientId id)
    {
        var parsed = Guid.TryParse(value, out var guid);
        id = new OAuthClientId(guid);
        return parsed;
    }

    public override string ToString() => Value.ToString();
}
