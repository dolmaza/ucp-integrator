namespace UcpIntegrator.Infrastructure.Ucp;

internal static class ProfileFetchLimits
{
    public const string ClientName = "ucp-profiles";
    public const int MaxBytes = 256 * 1024;
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);
}
