namespace UcpIntegrator.Application.Abstractions.Identity;

public interface ICurrentUser
{
    /// <summary>The authenticated admin's id, or <see langword="null"/> for anonymous requests.</summary>
    Guid? Id { get; }

    /// <summary>The network address the request came from, as the gateway sees it (behind a proxy, what the proxy forwards).</summary>
    string? ClientAddress { get; }
}
