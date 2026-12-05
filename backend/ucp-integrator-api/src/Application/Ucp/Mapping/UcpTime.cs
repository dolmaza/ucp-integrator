using System.Globalization;

namespace UcpIntegrator.Application.Ucp.Mapping;

public static class UcpTime
{
    /// <summary>RFC 3339 in UTC, as every UCP date-time is written.</summary>
    public static string Format(DateTimeOffset value) =>
        value.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
}
