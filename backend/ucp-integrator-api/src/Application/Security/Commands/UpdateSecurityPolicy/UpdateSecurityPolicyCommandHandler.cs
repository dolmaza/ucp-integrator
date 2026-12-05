using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Persistence;
using UcpIntegrator.Application.Abstractions.Security;
using UcpIntegrator.Application.Security.Dtos;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Security;

namespace UcpIntegrator.Application.Security.Commands.UpdateSecurityPolicy;

internal sealed class UpdateSecurityPolicyCommandHandler(
    ISecurityPolicyRepository repository, IUnitOfWork unitOfWork, ISecurityPolicySource source, TimeProvider clock)
    : ICommandHandler<UpdateSecurityPolicyCommand, SecurityPolicyDto>
{
    public async Task<Result<SecurityPolicyDto>> HandleAsync(UpdateSecurityPolicyCommand command, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        SecurityPolicy policy;
        if (await repository.GetAsync(cancellationToken) is { } existing)
        {
            var current = existing.EnsureRevision(command.Revision);
            var updated = current.IsSuccess
                ? existing.Update(command.RequireSignedRequests, command.NewAgentStatus, command.DefaultRateLimitPerMinute, command.DataRetentionDays, now)
                : current;
            if (updated.IsFailure)
            {
                return updated.Error;
            }

            policy = existing;
        }
        else
        {
            if (command.Revision != 0)
            {
                return SecurityPolicyErrors.StaleRevision;
            }

            var created = SecurityPolicy.Create(
                command.RequireSignedRequests, command.NewAgentStatus, command.DefaultRateLimitPerMinute, command.DataRetentionDays, now);
            if (created.IsFailure)
            {
                return created.Error;
            }

            policy = created.Value;
            repository.Add(policy);
        }

        var saved = await unitOfWork.SaveChangesAsync(SecurityPolicyErrors.StaleRevision, cancellationToken);
        if (saved.IsFailure)
        {
            return saved.Error;
        }

        source.Invalidate();
        return SecurityPolicyDto.From(policy, saved: true);
    }
}
