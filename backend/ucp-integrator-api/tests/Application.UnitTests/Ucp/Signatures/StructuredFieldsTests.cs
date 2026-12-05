using UcpIntegrator.Application.Ucp.Http;

namespace UcpIntegrator.Application.UnitTests.Ucp.Signatures;

public sealed class StructuredFieldsTests
{
    [Fact]
    public void Dictionary_ReadsInnerListsWithParameters()
    {
        const string input = "sig1=(\"@method\" \"@path\" \"signature-agent\";key=\"sig1\");created=1618884473;keyid=\"k-1\";tag=\"web-bot-auth\"";

        StructuredFields.TryParseDictionary(input, out var members).Should().BeTrue();

        var sig = members["sig1"];
        sig.InnerList!.Select(c => c.Text).Should().Equal("@method", "@path", "signature-agent");
        sig.InnerList![2].TextParameter("key").Should().Be("sig1");
        sig.IntegerParameter("created").Should().Be(1618884473);
        sig.TextParameter("keyid").Should().Be("k-1");
        StructuredFields.Serialize(sig).Should().Be(input["sig1=".Length..]);
    }

    [Fact]
    public void Dictionary_ReadsByteSequencesTokensAndBooleans()
    {
        StructuredFields.TryParseDictionary("sha-256=:AQID:, a=?1, b=tok/en, c;p=1", out var members).Should().BeTrue();

        members["sha-256"].Value.Should().BeEquivalentTo(new byte[] { 1, 2, 3 });
        members["a"].Value.Should().Be(true);
        members["b"].Value.Should().Be(new SfToken("tok/en"));
        members["c"].Value.Should().Be(true);
        members["c"].IntegerParameter("p").Should().Be(1);
        StructuredFields.SerializeDictionary(members).Should().Be("sha-256=:AQID:, a, b=tok/en, c;p=1");
    }

    [Theory]
    [InlineData("a=")]
    [InlineData("a=1,")]
    [InlineData("A=1")]
    [InlineData("a=(1 2")]
    [InlineData("a=:not base64!:")]
    [InlineData("a=\"unterminated")]
    [InlineData("a=1 b=2")]
    public void Dictionary_RejectsMalformedInput(string input) =>
        StructuredFields.TryParseDictionary(input, out _).Should().BeFalse();
}
