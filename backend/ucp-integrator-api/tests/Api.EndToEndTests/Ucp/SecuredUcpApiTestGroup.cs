namespace UcpIntegrator.Api.EndToEndTests.Ucp;

[CollectionDefinition(Name)]
public sealed class SecuredUcpApiTestGroup : ICollectionFixture<SecuredUcpApiFactory>
{
    public const string Name = "ucp-secured";
}
