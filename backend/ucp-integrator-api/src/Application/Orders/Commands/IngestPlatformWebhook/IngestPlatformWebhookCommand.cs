namespace UcpIntegrator.Application.Orders.Commands.IngestPlatformWebhook;

/// <param name="Body">The raw body as received; the signature is over these bytes.</param>
public sealed record IngestPlatformWebhookCommand(ReadOnlyMemory<byte> Body, IReadOnlyDictionary<string, string> Headers);
