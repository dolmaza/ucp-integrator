namespace UcpIntegrator.Application.Ucp.Profile;

/// <param name="RequestOrigin">The origin the request arrived on, used when no public base URL is configured.</param>
public sealed record GetBusinessProfileQuery(string RequestOrigin);
