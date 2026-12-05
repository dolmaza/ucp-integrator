namespace UcpIntegrator.Application.Ucp.Models.Common;

/// <param name="Amount">The reduction in minor units, as a positive number.</param>
public sealed record UcpAppliedDiscount(string Title, long Amount, string? Code = null);
