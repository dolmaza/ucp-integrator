using UcpIntegrator.Application.Ucp.Models.Common;

namespace UcpIntegrator.Application.Ucp;

public static class UcpOutcomes
{
    public static UcpOutcome<T> Accept<T>(T resource, bool created = false)
        where T : class => new(resource, null, created);

    public static UcpOutcome<T> Refuse<T>(UcpErrorResponse refusal)
        where T : class => new(null, refusal, false);
}
