using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Secrets;

public static class SecretErrors
{
    public static readonly Error NotFound = Error.NotFound("Secret.NotFound", "There is no secret with that name.");
}
