using UcpIntegrator.Application.Abstractions.Commerce.Models;
using UcpIntegrator.Application.Connectors.Canonical;
using UcpIntegrator.Domain.Connectors.Definitions;

namespace UcpIntegrator.Application.UnitTests.Connectors;

public sealed class MappingContractCheckerTests
{
    [Fact]
    public void Check_TheMockShopTemplateFitsTheContract()
    {
        var problems = ConnectorFixtures.MockShop.Operations
            .SelectMany(o => MappingContractChecker.Check(o.Value.Response, OperationContracts.Get(o.Key).OutputType, "operations", o.Key, "response"));

        problems.Should().BeEmpty();
    }

    [Fact]
    public void Check_ReportsUnknownFieldsWhereTheyAre()
    {
        var mapping = Fields(("ref", Value()), ("phone", Value()), ("nickname", Value()));

        var problems = MappingContractChecker.Check(mapping, typeof(CanonicalCustomer), "operations", "customer.findByPhone", "response");

        problems.Should().ContainSingle().Which.Location.Should().Be("/operations/customer.findByPhone/response/fields/nickname");
    }

    [Fact]
    public void Check_ReportsRequiredFieldsLeftUnmapped()
    {
        var problems = MappingContractChecker.Check(Fields(("ref", Value())), typeof(CanonicalCustomer), "r");

        problems.Should().ContainSingle().Which.Message.Should().Contain("phone");
    }

    [Fact]
    public void Check_ReportsAnObjectMappedAsAList()
    {
        var mapping = Fields(
            ("ref", Value()),
            ("status", Value()),
            ("total", new FieldMapping { Path = "$.totals[*]", Items = Value() }));

        var problems = MappingContractChecker.Check(mapping, typeof(CanonicalOrder), "r");

        problems.Should().ContainSingle().Which.Location.Should().Be("/r/fields/total");
    }

    private static FieldMapping Value() => new() { Path = "$.x" };

    private static FieldMapping Fields(params (string Name, FieldMapping Mapping)[] fields) =>
        new() { Fields = fields.ToDictionary(f => f.Name, f => f.Mapping) };
}
