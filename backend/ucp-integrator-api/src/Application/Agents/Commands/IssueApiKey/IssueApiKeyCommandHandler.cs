using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Agents.Dtos;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Agents;

namespace UcpIntegrator.Application.Agents.Commands.IssueApiKey;

internal sealed class IssueApiKeyCommandHandler(AgentChanges changes) : ICommandHandler<IssueApiKeyCommand, IssuedApiKeyDto>
{
    public async Task<Result<IssuedApiKeyDto>> HandleAsync(IssueApiKeyCommand command, CancellationToken cancellationToken)
    {
        var (secret, prefix, hash) = ApiKeys.Generate();
        AgentApiKey? issued = null;
        var saved = await changes.ApplyAsync(
            command.AgentId,
            (agent, now) =>
            {
                var key = agent.IssueApiKey(prefix, hash, command.Label, now);
                issued = key.IsSuccess ? key.Value : null;
                return key.IsSuccess ? Result.Success() : Result.Failure(key.Error);
            },
            cancellationToken);

        return saved.IsFailure
            ? saved.Error
            : new IssuedApiKeyDto(new ApiKeyDto(issued!.Id, issued.Prefix, issued.Label, issued.CreatedAt, issued.RevokedAt), secret);
    }
}
