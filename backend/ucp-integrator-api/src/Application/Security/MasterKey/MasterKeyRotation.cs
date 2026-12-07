using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Monitoring;
using UcpIntegrator.Application.Abstractions.Security;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Security.MasterKey;

/// <summary>Which master key seals what, and whether a previous key is still needed.</summary>
public sealed record GetMasterKeyStatusQuery;

/// <summary>Seals again under the current master key everything a previous one sealed (the rotation runbook's middle step).</summary>
public sealed record ResealUnderCurrentKeyCommand : IAdminAction
{
    public AdminActionDescription Describe() => AdminActionDescription.Of("master_key.reseal");
}

internal sealed class GetMasterKeyStatusQueryHandler(IMasterKeyRotation rotation) : IQueryHandler<GetMasterKeyStatusQuery, MasterKeyStatus>
{
    public async Task<Result<MasterKeyStatus>> HandleAsync(GetMasterKeyStatusQuery query, CancellationToken cancellationToken) =>
        await rotation.StatusAsync(cancellationToken);
}

internal sealed class ResealUnderCurrentKeyCommandHandler(IMasterKeyRotation rotation) : ICommandHandler<ResealUnderCurrentKeyCommand, ResealReport>
{
    public async Task<Result<ResealReport>> HandleAsync(ResealUnderCurrentKeyCommand command, CancellationToken cancellationToken) =>
        await rotation.ResealAsync(cancellationToken);
}
