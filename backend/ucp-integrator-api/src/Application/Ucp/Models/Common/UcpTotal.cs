namespace UcpIntegrator.Application.Ucp.Models.Common;

/// <param name="Amount">Minor units; discounts are negative.</param>
public sealed record UcpTotal(string Type, long Amount, string? DisplayText = null);
