using UcpIntegrator.Application.Ucp.Signatures;

namespace UcpIntegrator.Application.UnitTests.Ucp.Signatures;

public sealed class ContentDigestTests
{
    [Fact]
    public void Compute_IsSha256OverTheRawBytes() =>
        ContentDigest.Compute("{\"hello\": \"world\"}"u8).Should().Be("sha-256=:X48E9qOokqqrvdts8nOJRJN3OWDUoyWxBf7kbu9DBPE=:");

    [Fact]
    public void Matches_ChecksTheSha256Member()
    {
        var body = "{\"hello\": \"world\"}"u8.ToArray();

        ContentDigest.Matches(ContentDigest.Compute(body), body).Should().BeTrue();
        ContentDigest.Matches("sha-512=:AAAA:, " + ContentDigest.Compute(body), body).Should().BeTrue();
        ContentDigest.Matches(ContentDigest.Compute(body), "{\"hello\":\"world\"}"u8).Should().BeFalse();
        ContentDigest.Matches("sha-512=:AAAA:", body).Should().BeFalse();
        ContentDigest.Matches("garbage", body).Should().BeFalse();
    }
}
