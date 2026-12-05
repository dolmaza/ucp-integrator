using System.Text.Json;
using UcpIntegrator.Application.Abstractions.Commerce.Models;
using UcpIntegrator.Application.Abstractions.Linking;

namespace UcpIntegrator.Application.Linking;

/// <summary>The linked customer's details as the platform gave them, kept sealed on the link (ADR-0007).</summary>
public sealed record LinkedProfile(string Phone, string? FullName, string? Email)
{
    public static LinkedProfile From(CanonicalCustomer customer, string provenPhone) => new(provenPhone, Blank(customer.FullName), Blank(customer.Email));

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public static class LinkedProfiles
{
    public const string Purpose = "identity-link/profile";
    public const string PhonePurpose = "identity-link/phone";
    public const string PhoneHashPurpose = "identity-link/phone-hash";
    public const string OtpPurpose = "identity-link/otp";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static string Seal(this ILinkingProtector protector, LinkedProfile profile) =>
        protector.Seal(JsonSerializer.Serialize(profile, Json), Purpose);

    public static LinkedProfile? OpenProfile(this ILinkingProtector protector, string sealedProfile) =>
        protector.Open(sealedProfile, Purpose) is { } json ? JsonSerializer.Deserialize<LinkedProfile>(json, Json) : null;

    public static string HashPhone(this ILinkingProtector protector, string e164) => protector.KeyedHash(e164, PhoneHashPurpose);
}
