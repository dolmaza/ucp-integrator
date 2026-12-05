using UcpIntegrator.Domain.Store;

namespace UcpIntegrator.Domain.UnitTests.Store;

public sealed class StoreSettingsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_NormalizesTheProfile()
    {
        var settings = StoreSettings.Create(new StoreProfile("  Supra  ", "gel", "https://supra.ge"), BuyerFieldRequirements.Default, Now).Value;

        settings.Profile.Name.Should().Be("Supra");
        settings.Profile.Currency.Should().Be("GEL");
        settings.Revision.Should().Be(1);
    }

    [Fact]
    public void Create_RejectsAnEmptyNameAndNonWebUrls()
    {
        StoreSettings.Create(new StoreProfile(" ", "GEL"), BuyerFieldRequirements.Default, Now).Error.Should().Be(StoreSettingsErrors.NameRequired);
        StoreSettings.Create(new StoreProfile("Supra", "GEL", TermsUrl: "javascript:alert(1)"), BuyerFieldRequirements.Default, Now)
            .Error.Should().Be(StoreSettingsErrors.UrlInvalid);
    }

    [Fact]
    public void Update_BumpsTheRevision()
    {
        var settings = StoreSettings.Create(new StoreProfile("Supra", "GEL"), BuyerFieldRequirements.Default, Now).Value;

        settings.Update(new StoreProfile("Supra", "GEL"), new BuyerFieldRequirements(ContactRequirement.Phone, PersonalId: true), Now)
            .IsSuccess.Should().BeTrue();

        settings.Revision.Should().Be(2);
        settings.BuyerFields.PersonalId.Should().BeTrue();
        settings.EnsureRevision(1).Error.Should().Be(StoreSettingsErrors.StaleRevision);
    }
}
