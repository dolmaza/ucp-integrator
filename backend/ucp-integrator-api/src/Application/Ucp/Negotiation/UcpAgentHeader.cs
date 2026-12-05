using UcpIntegrator.Application.Ucp.Http;

namespace UcpIntegrator.Application.Ucp.Negotiation;

/// <summary>
/// The <c>UCP-Agent</c> request header, an RFC 8941 Dictionary such as <c>profile="https://agent.example/ucp"</c>.
/// A <c>version</c> parameter or member, when present, names the agent's protocol version up front.
/// </summary>
public sealed record UcpAgentHeader(string Profile, string? Version)
{
    public static bool TryParse(string? header, out UcpAgentHeader? parsed)
    {
        parsed = null;
        if (string.IsNullOrWhiteSpace(header) || !StructuredFields.TryParseDictionary(header, out var members))
        {
            return false;
        }

        if (!members.TryGetValue("profile", out var profile) || profile.Text is not { } profileUrl)
        {
            return false;
        }

        var version = profile.Parameters.GetValueOrDefault("version") as string
                      ?? (members.TryGetValue("version", out var member) ? member.Text : null);
        parsed = new UcpAgentHeader(profileUrl, version);
        return true;
    }
}
