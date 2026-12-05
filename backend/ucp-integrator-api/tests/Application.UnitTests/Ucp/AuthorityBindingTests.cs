using UcpIntegrator.Application.Ucp.Negotiation;

namespace UcpIntegrator.Application.UnitTests.Ucp;

public sealed class AuthorityBindingTests
{
    [Theory]
    [InlineData("dev.ucp.shopping.checkout", "https://ucp.dev/2026-08-25/schemas/shopping/checkout.json", true)]
    [InlineData("com.ucpintegration.shopping.buyer_identity", "https://ucpintegration.com/ucp/x.json", true)]
    [InlineData("com.example.payments.wallet", "https://payments.example.com/schema.json", true)]
    [InlineData("dev.ucp.shopping.checkout", "https://evil.example/schemas/checkout.json", false)]
    [InlineData("dev.ucp.shopping.checkout", "https://ucp.dev.evil.example/checkout.json", false)]
    [InlineData("dev.ucpx.shopping", "https://ucp.dev/checkout.json", false)]
    [InlineData("dev.ucp.shopping.checkout", "http://ucp.dev/checkout.json", false)]
    [InlineData("dev.ucp.shopping.checkout", null, false)]
    public void IsValid_BindsTheNamespaceToTheSchemaHost(string name, string? schema, bool valid) =>
        AuthorityBinding.IsValid(name, schema).Should().Be(valid);
}
