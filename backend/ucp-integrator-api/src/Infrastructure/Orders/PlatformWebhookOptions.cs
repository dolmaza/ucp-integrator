namespace UcpIntegrator.Infrastructure.Orders;

/// <summary>
/// How the e-commerce platform signs its order webhooks, and where the order reference sits in the body. Platforms
/// differ only in these details: WooCommerce sends <c>X-WC-Webhook-Signature</c> as base64 of HMAC-SHA256 with the
/// order in <c>$.id</c>; the mock shop sends <c>X-Shop-Signature: sha256=&lt;hex&gt;</c> with <c>$.order_id</c>.
/// </summary>
public sealed class PlatformWebhookOptions
{
    public const string SectionName = "PlatformWebhooks";

    /// <summary>Off by default: the endpoint answers 404 until a platform is set up to call it.</summary>
    public bool Enabled { get; init; }

    public string SignatureHeader { get; init; } = "X-Shop-Signature";

    /// <summary>
    /// The header carrying when the webhook was signed, in Unix seconds (security review L3). The signature is then
    /// over <c>{timestamp}.{body}</c>, and a webhook older or newer than <see cref="MaxAge"/> is refused, so a
    /// captured one cannot be replayed later. Empty turns this off, for a platform that can only sign the body: its
    /// webhooks can then be replayed for as long as the secret stands.
    /// </summary>
    public string TimestampHeader { get; init; } = "X-Shop-Timestamp";

    /// <summary>How far a webhook's timestamp may be from this server's clock.</summary>
    public TimeSpan MaxAge { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>Text before the signature value, e.g. <c>sha256=</c>.</summary>
    public string SignaturePrefix { get; init; } = string.Empty;

    /// <summary><c>hex</c> or <c>base64</c>.</summary>
    public string SignatureEncoding { get; init; } = "hex";

    /// <summary>JSONPath to the order reference(s) in the body.</summary>
    public string OrderRefPath { get; init; } = "$.order_id";

    /// <summary>The vault secret holding the shared HMAC key; set it under Secrets in the console.</summary>
    public string SecretName { get; init; } = "platform-webhook-secret";

    /// <summary>Used when the vault holds no secret, and only in Development (the local mock shop's shared secret).</summary>
    public string? DevelopmentSecret { get; init; }
}
