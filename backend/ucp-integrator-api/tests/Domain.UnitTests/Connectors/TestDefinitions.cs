using UcpIntegrator.Domain.Connectors.Definitions;
using UcpIntegrator.Domain.Connectors.Operations;

namespace UcpIntegrator.Domain.UnitTests.Connectors;

internal static class TestDefinitions
{
    public static OperationDefinition Operation(string path = "/x") => new()
    {
        Path = path,
        Response = new FieldMapping { Fields = new Dictionary<string, FieldMapping> { ["id"] = new() { Path = "$.id" } } },
    };

    public static ConnectorDefinition With(IEnumerable<string> operations, params PaymentPath[] paths) => new()
    {
        BaseUrl = "https://shop.example/api",
        PaymentPaths = paths,
        Operations = operations.ToDictionary(k => k, _ => Operation()),
    };

    public static ConnectorDefinition Required(params PaymentPath[] paths) =>
        With(OperationCatalog.All.Where(o => o.Required).Select(o => o.Key), paths);

    /// <summary>Every required operation and the cash-on-delivery path: publishable.</summary>
    public static ConnectorDefinition Complete() => Required(PaymentPath.CashOnDelivery);
}
