namespace UcpIntegrator.Api.EndToEndTests.Ucp;

[CollectionDefinition(Name)]
public sealed class UcpApiTestGroup : ICollectionFixture<UcpApiFactory>
{
    public const string Name = "ucp";
}
