using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace UcpIntegrator.Api.EndToEndTests.Ucp;

/// <summary>Store settings and fallback shipping rules through the admin API.</summary>
[Collection(UcpApiTestGroup.Name)]
public sealed class SettingsTests(UcpApiFactory factory)
{
    [Fact]
    public async Task ShippingRules_AreSavedWithOptimisticConcurrency()
    {
        using var admin = await factory.CreateAdminClientAsync();

        var initial = await admin.GetFromJsonAsync<JsonObject>("/admin/shipping-rules");
        initial!["connectorQuotesFulfillment"]!.GetValue<bool>().Should().BeTrue("the mock-shop connector quotes shipping itself");

        var rules = new
        {
            revision = initial["revision"]!.GetValue<int>(),
            currency = "GEL",
            rates = new[]
            {
                new { id = "tbilisi", title = "Tbilisi courier", kind = "delivery", priceMinor = 500L, areas = new[] { "Tbilisi" }, freeFromMinor = (long?)10000, estimate = "1-2 days", pickupAddress = (string?)null },
            },
        };
        using var saved = await admin.PutAsJsonAsync("/admin/shipping-rules", rules);
        saved.StatusCode.Should().Be(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync());

        using var stale = await admin.PutAsJsonAsync("/admin/shipping-rules", rules);
        stale.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task StoreSettings_StartFromDefaultsAndRejectBadInput()
    {
        using var admin = await factory.CreateAdminClientAsync();

        var settings = await admin.GetFromJsonAsync<JsonObject>("/admin/store-settings");
        settings!["currency"]!.GetValue<string>().Should().Be("GEL");
        settings["buyerFields"]!["contact"]!.GetValue<string>().Should().Be("emailOrPhone");

        using var invalid = await admin.PutAsJsonAsync("/admin/store-settings", new
        {
            revision = settings["revision"]!.GetValue<int>(),
            name = "",
            currency = "GEL",
            buyerFields = new { contact = "email", fullName = true, personalId = false, district = false, landmark = false },
        });
        invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
