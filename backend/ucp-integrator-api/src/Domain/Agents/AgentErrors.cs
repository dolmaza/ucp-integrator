using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Domain.Agents;

public static class AgentErrors
{
    public static readonly Error NotFound = Error.NotFound("Agent.NotFound", "This agent is not in the registry.");

    public static readonly Error ProfileUrlInvalid = Error.Validation(
        "Agent.ProfileUrlInvalid", "The profile must be an absolute https address without credentials or fragment, at most 2048 characters.");

    public static readonly Error AlreadyRegistered = Error.Conflict("Agent.AlreadyRegistered", "An agent with this profile is already in the registry.");

    public static readonly Error NameInvalid = Error.Validation("Agent.NameInvalid", $"Give the agent a name of at most {Agent.MaxNameLength} characters.");

    public static readonly Error RateLimitInvalid = Error.Validation(
        "Agent.RateLimitInvalid", $"A rate limit is between 1 and {Agent.MaxRateLimitPerMinute} requests a minute.");

    public static readonly Error ApiKeyLabelInvalid = Error.Validation(
        "Agent.ApiKeyLabelInvalid", $"Label the key with at most {AgentApiKey.MaxLabelLength} characters.");

    public static readonly Error TooManyApiKeys = Error.Conflict(
        "Agent.TooManyApiKeys", $"An agent can hold at most {Agent.MaxActiveApiKeys} active keys. Revoke one first.");

    public static readonly Error ApiKeyNotFound = Error.NotFound("Agent.ApiKeyNotFound", "This agent has no such API key.");

    public static readonly Error ChangedConcurrently = Error.Conflict(
        "Agent.ChangedConcurrently", "Someone else changed this agent. Reload and try again.");
}
