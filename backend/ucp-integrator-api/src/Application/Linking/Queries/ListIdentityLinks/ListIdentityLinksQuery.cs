namespace UcpIntegrator.Application.Linking.Queries.ListIdentityLinks;

/// <param name="IncludeRevoked">Also list links that were revoked.</param>
public sealed record ListIdentityLinksQuery(bool IncludeRevoked = false);
