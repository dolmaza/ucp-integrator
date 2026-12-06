using System.Text;
using System.Text.Json.Nodes;
using UcpIntegrator.Infrastructure.Monitoring;

namespace UcpIntegrator.Infrastructure.IntegrationTests.Monitoring;

public sealed class PayloadMaskerTests
{
    [Fact]
    public void Mask_HidesPersonalDataAtAnyDepth_AndKeepsTheRest()
    {
        var payload = """
            {
              "line_items": [{ "item": { "id": "101", "title": "Saperavi 2019" }, "quantity": 2 }],
              "buyer": { "first_name": "Nino", "last_name": "Beridze", "email": "nino@example.ge", "phone_number": "+995555123456",
                         "personal_id": "01001012345" },
              "fulfillment": { "methods": [{ "destinations": [{ "street_address": "12 Rustaveli Ave", "address_locality": "Tbilisi",
                                                                "address_country": "GE", "district": "Mtatsminda" }] }] }
            }
            """;

        var masked = JsonNode.Parse(PayloadMasker.Mask(Encoding.UTF8.GetBytes(payload))!)!;

        masked["line_items"]![0]!["item"]!["title"]!.GetValue<string>().Should().Be("Saperavi 2019");
        var buyer = masked["buyer"]!;
        buyer["first_name"]!.GetValue<string>().Should().Be("•••");
        buyer["last_name"]!.GetValue<string>().Should().Be("•••");
        buyer["email"]!.GetValue<string>().Should().Be("n•••@example.ge");
        buyer["phone_number"]!.GetValue<string>().Should().Be("+995 ••• ••• •56");
        buyer["personal_id"]!.GetValue<string>().Should().Be("•••");
        var destination = masked["fulfillment"]!["methods"]![0]!["destinations"]![0]!;
        destination["street_address"]!.GetValue<string>().Should().Be("•••");
        destination["district"]!.GetValue<string>().Should().Be("•••");
        destination["address_country"]!.GetValue<string>().Should().Be("GE");
        masked.ToJsonString().Should().NotContain("Beridze").And.NotContain("123456").And.NotContain("Rustaveli");
    }

    [Fact]
    public void Mask_ReplacesSecretsWhole()
    {
        var payload = """
            { "payment": { "instruments": [{ "credential": { "type": "token", "token": "tok_live_abc" } }] },
              "ap2": { "checkout_mandate": "eyJhbGciOi.payload.sig~disclosure~kb" },
              "refresh_token": "rt_123" }
            """;

        var masked = PayloadMasker.Mask(Encoding.UTF8.GetBytes(payload))!;

        masked.Should().NotContain("tok_live_abc").And.NotContain("eyJhbGciOi").And.NotContain("rt_123");
        JsonNode.Parse(masked)!["payment"]!["instruments"]![0]!["credential"]!.GetValue<string>().Should().Be(PayloadMasker.Redacted);
    }

    [Fact]
    public void Mask_HidesPersonalValuesOfAnyJsonType()
    {
        // Typed deserialization would reject these, but the audit log keeps the raw request all the same.
        var payload = """
            { "buyer": { "phone_number": 995555123456, "email": { "user": "nino", "domain": "example.ge" },
                         "first_name": ["Nino", { "alt": "Nina" }], "personal_id": 1001012345, "last_name": null } }
            """;

        var masked = PayloadMasker.Mask(Encoding.UTF8.GetBytes(payload))!;

        var buyer = JsonNode.Parse(masked)!["buyer"]!;
        buyer["phone_number"]!.GetValue<string>().Should().Be("•••");
        buyer["email"]!.GetValue<string>().Should().Be("•••");
        buyer["first_name"]!.AsArray().Select(name => name!.GetValue<string>()).Should().Equal("•••", "•••");
        buyer["personal_id"]!.GetValue<string>().Should().Be("•••");
        buyer["last_name"].Should().BeNull();
        masked.Should().NotContain("123456").And.NotContain("nino").And.NotContain("Nina").And.NotContain("1001012345");
    }

    [Fact]
    public void Mask_NotesAPayloadThatIsNotJson()
    {
        PayloadMasker.Mask("not json"u8).Should().Be("[not JSON: 8 bytes]");
        PayloadMasker.Mask([]).Should().BeNull();
    }
}
