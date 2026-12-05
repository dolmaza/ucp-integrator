using System.Text;
using System.Text.Json.Nodes;
using UcpIntegrator.Application.Ap2;

namespace UcpIntegrator.Application.UnitTests.Ap2;

/// <summary>The examples of RFC 8785 (JSON Canonicalization Scheme).</summary>
public sealed class JcsTests
{
    private static string Canonical(string json) => Encoding.UTF8.GetString(Jcs.Canonicalize(JsonNode.Parse(json)));

    [Fact]
    public void Rfc8785_Section3_2_2_Sample()
    {
        var input = new JsonObject
        {
            ["numbers"] = JsonNode.Parse("[333333333.33333329, 1E30, 4.50, 2e-3, 0.000000000000000000000000001]"),
            ["string"] = "€$\u000F\nA'B\"\\\\\"/",
            ["literals"] = new JsonArray(null, true, false),
        };

        Encoding.UTF8.GetString(Jcs.Canonicalize(input))
            .Should().Be("""{"literals":[null,true,false],"numbers":[333333333.3333333,1e+30,4.5,0.002,1e-27],"string":"€$\u000f\nA'B\"\\\\\"/"}""");
    }

    [Fact]
    public void Rfc8785_Section3_2_3_SortsByUtf16CodeUnits()
    {
        const string input = """
            {
              "€": "Euro Sign",
              "\r": "Carriage Return",
              "דּ": "Hebrew Letter Dalet With Dagesh",
              "1": "One",
              "😀": "Emoji: Grinning Face",
              "\u0080": "Control",
              "ö": "Latin Small Letter O With Diaeresis"
            }
            """;

        var values = JsonNode.Parse(Canonical(input))!.AsObject().Select(p => (string)p.Value!);

        values.Should().Equal(
            "Carriage Return", "One", "Control", "Latin Small Letter O With Diaeresis", "Euro Sign", "Emoji: Grinning Face",
            "Hebrew Letter Dalet With Dagesh");
    }

    [Theory]
    [InlineData(0d, "0")]
    [InlineData(5e-324, "5e-324")]
    [InlineData(1.7976931348623157e308, "1.7976931348623157e+308")]
    [InlineData(1e21, "1e+21")]
    [InlineData(1e20, "100000000000000000000")]
    [InlineData(9007199254740992d, "9007199254740992")]
    [InlineData(0.000001, "0.000001")]
    [InlineData(1e-7, "1e-7")]
    [InlineData(-1.5, "-1.5")]
    [InlineData(123.456, "123.456")]
    [InlineData(295147905179352830000d, "295147905179352830000")]
    public void Rfc8785_AppendixB_Numbers(double number, string expected) =>
        Jcs.EcmaScriptNumber(number).Should().Be(expected);

    [Fact]
    public void IntegersBeyondDoublePrecision_TakeTheDoublesForm() =>
        Canonical("[9007199254740993, 3450, -12]").Should().Be("[9007199254740992,3450,-12]");
}
