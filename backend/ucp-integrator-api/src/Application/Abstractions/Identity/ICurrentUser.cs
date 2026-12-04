namespace UcpIntegrator.Application.Abstractions.Identity;

public interface ICurrentUser
{
    /// <summary>The authenticated admin's id, or <see langword="null"/> for anonymous requests.</summary>
    Guid? Id { get; }
}
