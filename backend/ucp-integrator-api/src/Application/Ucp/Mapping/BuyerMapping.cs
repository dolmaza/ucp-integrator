using UcpIntegrator.Application.Abstractions.Commerce.Models;
using UcpIntegrator.Application.Ucp.Models.Common;

namespace UcpIntegrator.Application.Ucp.Mapping;

public static class BuyerMapping
{
    public static UcpBuyer? ToUcp(BuyerIdentity? buyer, bool withIdentity)
    {
        if (buyer is null)
        {
            return null;
        }

        var (first, last) = SplitName(buyer.FullName);
        return new UcpBuyer
        {
            FirstName = first,
            LastName = last,
            Email = buyer.Email,
            PhoneNumber = buyer.Phone,
            PersonalId = withIdentity ? buyer.PersonalId : null,
            PassportNo = withIdentity ? buyer.PassportNo : null,
        };
    }

    /// <summary>
    /// The buyer to hand the platform. Without the buyer identity extension the agent cannot speak about personal
    /// IDs, so whatever the platform already holds for them is kept.
    /// </summary>
    public static BuyerIdentity ToCanonical(UcpBuyer buyer, bool withIdentity, BuyerIdentity? current) => new(
        FullName: JoinName(buyer.FirstName, buyer.LastName),
        Email: Blank(buyer.Email),
        Phone: Blank(buyer.PhoneNumber),
        PersonalId: withIdentity ? Blank(buyer.PersonalId) : current?.PersonalId,
        PassportNo: withIdentity ? Blank(buyer.PassportNo) : current?.PassportNo);

    public static string? JoinName(string? first, string? last)
    {
        var joined = string.Join(' ', new[] { first, last }.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!.Trim()));
        return joined.Length == 0 ? null : joined;
    }

    public static (string? First, string? Last) SplitName(string? fullName)
    {
        if (string.IsNullOrWhiteSpace(fullName))
        {
            return (null, null);
        }

        var trimmed = fullName.Trim();
        var space = trimmed.IndexOf(' ', StringComparison.Ordinal);
        return space < 0 ? (trimmed, null) : (trimmed[..space], trimmed[(space + 1)..].Trim());
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
