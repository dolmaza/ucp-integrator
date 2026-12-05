using UcpIntegrator.Application.Ucp.Models.Common;

namespace UcpIntegrator.Application.Ucp;

/// <summary>
/// What a UCP operation answered: the resource, or a business refusal with no resource to return (HTTP 200 and
/// <c>ucp.status: "error"</c>, as when every requested item is unavailable).
/// </summary>
public sealed record UcpOutcome<T>
    where T : class
{
    internal UcpOutcome(T? resource, UcpErrorResponse? refusal, bool created)
    {
        Resource = resource;
        Refusal = refusal;
        Created = created;
    }

    public T? Resource { get; }

    public UcpErrorResponse? Refusal { get; }

    /// <summary>The operation created the resource (201).</summary>
    public bool Created { get; }
}
