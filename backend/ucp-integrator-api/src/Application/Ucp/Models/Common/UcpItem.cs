namespace UcpIntegrator.Application.Ucp.Models.Common;

/// <param name="Price">Unit price in minor units.</param>
public sealed record UcpItem(string Id, string Title, long Price, string? ImageUrl = null);
