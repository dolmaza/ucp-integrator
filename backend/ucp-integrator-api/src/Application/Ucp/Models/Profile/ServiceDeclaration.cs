namespace UcpIntegrator.Application.Ucp.Models.Profile;

public sealed record ServiceDeclaration(string Version, string Spec, string Transport, string Endpoint, string Schema);
