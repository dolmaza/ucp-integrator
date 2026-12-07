using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Abstractions.Agents;
using UcpIntegrator.Application.Abstractions.Persistence;
using UcpIntegrator.Application.Abstractions.Security;
using UcpIntegrator.Application.Ucp;
using UcpIntegrator.Application.Ucp.Signatures;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Agents;

namespace UcpIntegrator.Application.Agents;

/// <summary>
/// The gate every UCP request passes after negotiation (ADR-0012): checks the body digest, verifies the request
/// signature and any API key against the agent named in <c>UCP-Agent</c>, enrolls a first-time agent with the status
/// the policy gives new agents, admits only allowed agents, and spends one token of the agent's rate limit.
/// </summary>
public sealed partial class AgentAuthenticator(
    RequestSignatureVerifier signatures,
    IAgentDirectory directory,
    IAgentRepository agents,
    IUnitOfWork unitOfWork,
    ISecurityPolicySource policies,
    IAgentRateLimiter rateLimiter,
    IOptions<UcpOptions> options,
    TimeProvider clock,
    ILogger<AgentAuthenticator> logger)
{
    /// <param name="profileUrl">The negotiated agent profile, as <see cref="Uri.AbsoluteUri"/>.</param>
    public async Task<AgentAdmission> AdmitAsync(HttpMessageView request, Uri profileUrl, CancellationToken cancellationToken)
    {
        if (request.Header(ContentDigest.HeaderName) is { } digest && !ContentDigest.Matches(digest, request.Body.Span))
        {
            return AgentAdmission.Refuse(UcpErrors.DigestMismatch);
        }

        var identity = profileUrl.AbsoluteUri;
        var signature = await signatures.VerifyAsync(request, profileUrl, cancellationToken);
        if (signature.Outcome == SignatureOutcome.Failed)
        {
            LogRefused(logger, profileUrl.Host, signature.Error!.Code);
            return AgentAdmission.Refuse(signature.Error);
        }

        var method = signature.Outcome == SignatureOutcome.Verified ? AgentAuthMethod.Signature : AgentAuthMethod.None;
        AgentAccess? access = null;
        if (request.Header(ApiKeys.HeaderName) is { } presented)
        {
            access = ApiKeys.TryParse(presented, out var prefix, out var hash)
                ? await directory.FindByApiKeyAsync(prefix, hash, cancellationToken)
                : null;

            // Identity binding (overview, Authentication Mechanisms): the key's agent must be the one UCP-Agent names.
            if (access is null || !string.Equals(access.ProfileUrl, identity, StringComparison.Ordinal))
            {
                LogRefused(logger, profileUrl.Host, UcpErrorCodes.ApiKeyInvalid);
                return AgentAdmission.Refuse(UcpErrors.ApiKeyInvalid);
            }

            method = method == AgentAuthMethod.None ? AgentAuthMethod.ApiKey : method;
        }

        var policy = await policies.GetAsync(cancellationToken);
        if (method == AgentAuthMethod.None && policy.RequireSignedRequests)
        {
            return AgentAdmission.Refuse(UcpErrors.SignatureMissing(
                "This business requires signed requests: sign with RFC 9421 using a key from your profile's keys[], or send an X-API-Key."));
        }

        access ??= await directory.FindByProfileUrlAsync(identity, cancellationToken);
        if (access is null)
        {
            // An agent is its exact profile URL, so one origin could enrol without end by varying it.
            // Counting and enrolling are one step per origin, so a burst of first contacts cannot pass the cap together.
            var origin = profileUrl.GetLeftPart(UriPartial.Authority);
            await agents.LockOriginAsync(origin, cancellationToken);
            if (await agents.CountDiscoveredAtOriginAsync(origin, cancellationToken) >= options.Value.MaxDiscoveredAgentsPerOrigin)
            {
                await unitOfWork.SaveChangesAsync(AgentErrors.AlreadyRegistered, cancellationToken);
                LogRefused(logger, profileUrl.Host, UcpErrorCodes.ProfileNotTrusted);
                return AgentAdmission.Refuse(UcpErrors.ProfileNotTrusted(
                    "This store has already enrolled as many agents from this origin as it accepts on first contact; ask the store to register this agent."));
            }

            access = await EnrollAsync(identity, policy, cancellationToken);
        }

        if (access is null)
        {
            return AgentAdmission.Refuse(UcpErrors.ServiceUnavailable);
        }

        switch (access.Status)
        {
            case AgentStatus.PendingApproval:
                return AgentAdmission.Refuse(UcpErrors.ProfileNotTrusted("This agent is waiting for the store to approve it."));
            case AgentStatus.Denied:
                return AgentAdmission.Refuse(UcpErrors.ProfileNotTrusted("This store does not accept requests from this agent."));
        }

        var limit = await rateLimiter.AcquireAsync(access.Id, access.RateLimitPerMinute ?? policy.DefaultRateLimitPerMinute, cancellationToken);
        if (!limit.Allowed)
        {
            return AgentAdmission.Throttle(limit.RetryAfter);
        }

        await directory.RecordSeenAsync(access.Id, method, clock.GetUtcNow(), cancellationToken);
        return AgentAdmission.Admit(access.Id, method);
    }

    /// <summary>First contact: the agent joins the registry with the status the policy gives new agents.</summary>
    private async Task<AgentAccess?> EnrollAsync(string profileUrl, SecurityPolicySnapshot policy, CancellationToken cancellationToken)
    {
        var discovered = Agent.Discover(profileUrl, policy.NewAgentStatus, clock.GetUtcNow());
        if (discovered.IsFailure)
        {
            await unitOfWork.SaveChangesAsync(AgentErrors.AlreadyRegistered, cancellationToken);
            return null;
        }

        agents.Add(discovered.Value);
        var saved = await unitOfWork.SaveChangesAsync(AgentErrors.AlreadyRegistered, cancellationToken);
        if (saved.IsSuccess)
        {
            LogEnrolled(logger, discovered.Value.Name, discovered.Value.Status);
            directory.Invalidate();
            return new AgentAccess(discovered.Value.Id, profileUrl, discovered.Value.Status, null);
        }

        // Another request enrolled it first.
        directory.Invalidate();
        return await directory.FindByProfileUrlAsync(profileUrl, cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "New agent {Name} enrolled as {Status}")]
    private static partial void LogEnrolled(ILogger logger, string name, AgentStatus status);

    [LoggerMessage(Level = LogLevel.Information, Message = "Agent request from {Host} refused: {Code}")]
    private static partial void LogRefused(ILogger logger, string host, string code);
}
