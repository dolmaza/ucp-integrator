namespace UcpIntegrator.Application.Ucp.Models.Catalog;

/// <param name="Match"><c>exact</c> when the input named this variant, <c>featured</c> when it named its product.</param>
public sealed record InputCorrelation(string Id, string Match);
