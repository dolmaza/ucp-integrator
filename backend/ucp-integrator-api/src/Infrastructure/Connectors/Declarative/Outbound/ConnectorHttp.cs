namespace UcpIntegrator.Infrastructure.Connectors.Declarative.Outbound;

internal static class ConnectorHttp
{
    /// <summary>The named HttpClient every connector call goes through: guarded sockets, no redirects, no cookies, no proxy.</summary>
    public const string ClientName = "connector";
}
