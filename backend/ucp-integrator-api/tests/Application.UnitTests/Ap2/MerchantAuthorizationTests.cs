using System.Buffers.Text;
using System.Text;
using System.Text.Json.Nodes;
using Moq;
using UcpIntegrator.Application.Abstractions.Security;
using UcpIntegrator.Application.Ap2;
using UcpIntegrator.Application.SigningKeys.Dtos;
using UcpIntegrator.Application.UnitTests.Ucp.Signatures;
using UcpIntegrator.Domain.SigningKeys;

namespace UcpIntegrator.Application.UnitTests.Ap2;

public sealed class MerchantAuthorizationTests : IDisposable
{
    private readonly MandateKey _key = new("business_key");
    private readonly List<SigningKeyDto> _published = [];
    private readonly MerchantAuthorization _authorization;

    public MerchantAuthorizationTests()
    {
        _published.Add(_key.Published());
        var keys = new Mock<ISigningKeyProvider>();
        keys.Setup(k => k.GetActiveAsync(It.IsAny<CancellationToken>())).ReturnsAsync(_key);
        var read = new Mock<ISigningKeyReadService>();
        read.Setup(r => r.ListAsync(It.IsAny<CancellationToken>())).ReturnsAsync(() => _published);
        _authorization = new MerchantAuthorization(keys.Object, read.Object, new EcOnlyVerifier(), new FixedClock(Mandates.Now));
    }

    private static JsonObject Checkout() => JsonNode.Parse("""
        { "id": "chk_1", "totals": [{ "type": "total", "amount": 3450 }], "currency": "GEL", "ap2": { "merchant_authorization": "x..y" } }
        """)!.AsObject();

    [Fact]
    public async Task Sign_IsADetachedJwsOverTheCanonicalCheckoutWithoutAp2()
    {
        var detached = await _authorization.SignAsync(Checkout(), CancellationToken.None);

        var parts = detached!.Split('.');
        parts[1].Should().BeEmpty();
        var header = JsonNode.Parse(Base64Url.DecodeFromChars(parts[0]))!;
        header["alg"]!.GetValue<string>().Should().Be("ES256");
        header["kid"]!.GetValue<string>().Should().Be("business_key");

        var attached = MerchantAuthorization.Attach(detached, Checkout())!;
        Encoding.UTF8.GetString(Base64Url.DecodeFromChars(attached.Split('.')[1]))
            .Should().Be("""{"currency":"GEL","id":"chk_1","totals":[{"amount":3450,"type":"total"}]}""");
    }

    [Fact]
    public async Task TheAttachedForm_VerifiesAsTheCheckoutJwt()
    {
        var detached = await _authorization.SignAsync(Checkout(), CancellationToken.None);

        var (checkout, failure) = await _authorization.VerifyCheckoutJwtAsync(MerchantAuthorization.Attach(detached!, Checkout())!, CancellationToken.None);

        failure.Should().BeNull();
        checkout!["id"]!.GetValue<string>().Should().Be("chk_1");
    }

    [Fact]
    public async Task AnAlteredCheckout_DoesNotVerify()
    {
        var detached = await _authorization.SignAsync(Checkout(), CancellationToken.None);
        var altered = Checkout();
        altered["totals"]![0]!["amount"] = 1;

        (await _authorization.VerifyCheckoutJwtAsync(MerchantAuthorization.Attach(detached!, altered)!, CancellationToken.None))
            .Failure!.Code.Should().Be(Ap2ErrorCodes.MerchantAuthorizationInvalid);
    }

    [Fact]
    public async Task AKeyNoLongerPublished_DoesNotVerify()
    {
        var detached = await _authorization.SignAsync(Checkout(), CancellationToken.None);
        _published[0] = _key.Published(SigningKeyStatus.Revoked);

        (await _authorization.VerifyCheckoutJwtAsync(MerchantAuthorization.Attach(detached!, Checkout())!, CancellationToken.None))
            .Failure.Should().NotBeNull();
    }

    public void Dispose() => _key.Dispose();
}
