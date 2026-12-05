using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Abstractions.Commerce;
using UcpIntegrator.Application.Abstractions.Ucp;
using UcpIntegrator.Application.Payments;
using UcpIntegrator.Application.Ucp.Profile;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Ucp.Negotiation;

/// <summary>
/// Runs on every UCP request (overview, Business Requirements): resolves the agent's profile from
/// <c>UCP-Agent</c>, checks its protocol version and intersects capabilities.
/// </summary>
public sealed class UcpNegotiator(
    IPlatformProfileFetcher profiles, IActiveConnector connector, PaymentSettingsProvider payments, IOptions<UcpOptions> options)
{
    public async Task<Result<UcpSession>> NegotiateAsync(string? ucpAgentHeader, CancellationToken cancellationToken)
    {
        if (!UcpAgentHeader.TryParse(ucpAgentHeader, out var header))
        {
            return UcpErrors.InvalidProfileUrl("Send a UCP-Agent header naming your profile, e.g. profile=\"https://agent.example/.well-known/ucp\".");
        }

        if (header!.Version is { } announced && announced != UcpProtocol.Version)
        {
            return UcpErrors.VersionUnsupported(announced);
        }

        if (!TryProfileUrl(header.Profile, out var profileUrl))
        {
            return UcpErrors.InvalidProfileUrl("The UCP-Agent profile must be an absolute https URL.");
        }

        var fetched = await profiles.FetchAsync(profileUrl!, cancellationToken);
        if (fetched.IsFailure)
        {
            return fetched.Error;
        }

        var profile = PlatformProfile.Parse(fetched.Value);
        if (profile.IsFailure)
        {
            return profile.Error;
        }

        if (profile.Value.Version != UcpProtocol.Version)
        {
            return UcpErrors.VersionUnsupported(profile.Value.Version);
        }

        if (await connector.GetAsync(cancellationToken) is not { } ports)
        {
            return UcpErrors.ServiceUnavailable;
        }

        var active = CapabilityNegotiator.Intersect(BusinessCapabilities.For(ports.Manifest), profile.Value.CapabilityVersions);
        var handlers = PaymentHandlers.Offered(ports.Manifest, await payments.CurrentAsync(cancellationToken));
        return new UcpSession(UcpProtocol.Version, profileUrl!.AbsoluteUri, active, ports, handlers);
    }

    private bool TryProfileUrl(string value, out Uri? url) =>
        Uri.TryCreate(value, UriKind.Absolute, out url)
        && string.IsNullOrEmpty(url.UserInfo)
        && string.IsNullOrEmpty(url.Fragment)
        && (url.Scheme == Uri.UriSchemeHttps || (options.Value.AllowInsecureProfileUrls && url.Scheme == Uri.UriSchemeHttp));
}
