using System.Reflection;
using NetArchTest.Rules;

namespace UcpIntegrator.ArchitectureTests;

public sealed class LayerDependencyTests
{
    private const string Domain = "UcpIntegrator.Domain";
    private const string Application = "UcpIntegrator.Application";
    private const string Infrastructure = "UcpIntegrator.Infrastructure";
    private const string Api = "UcpIntegrator.Api";
    private const string Worker = "UcpIntegrator.Worker";

    private static readonly Assembly DomainAssembly = Assembly.Load(Domain);
    private static readonly Assembly ApplicationAssembly = typeof(Application.DependencyInjection).Assembly;
    private static readonly Assembly BuildingBlocksAssembly = typeof(BuildingBlocks.Results.Result).Assembly;

    [Fact]
    public void BuildingBlocks_DependsOnNoOtherLayer() =>
        AssertNoDependency(BuildingBlocksAssembly, Domain, Application, Infrastructure, Api, Worker);

    [Fact]
    public void Domain_DependsOnlyOnBuildingBlocks() =>
        AssertNoDependency(DomainAssembly, Application, Infrastructure, Api, Worker);

    [Fact]
    public void Domain_HasNoFrameworkDependencies() =>
        AssertNoDependency(DomainAssembly, "Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore", "MediatR", "FluentValidation");

    [Fact]
    public void Application_DoesNotDependOnInfrastructureOrApi() =>
        AssertNoDependency(ApplicationAssembly, Infrastructure, Api, Worker);

    [Fact]
    public void Infrastructure_KnowsNeitherHost() =>
        AssertNoDependency(typeof(Infrastructure.DependencyInjection).Assembly, Api, Worker);

    [Fact]
    public void TheHosts_AreIndependent()
    {
        AssertNoDependency(typeof(UcpIntegrator.Api.Extensions.EndpointExtensions).Assembly, Worker);
        AssertNoDependency(typeof(UcpIntegrator.Worker.Jobs.PeriodicJob).Assembly, Api);
    }

    [Fact]
    public void Application_DoesNotReferenceEfCore() =>
        AssertNoDependency(ApplicationAssembly, "Microsoft.EntityFrameworkCore");

    [Fact]
    public void Application_KeepsTheConnectorEngineLibrariesInInfrastructure() =>
        AssertNoDependency(ApplicationAssembly, "Scriban", "Json.Path", "Dapper", "Npgsql");

    [Fact]
    public void ConnectorEngine_KnowsNothingOfTheUcpWireFormat()
    {
        // The engine speaks the canonical contract only; UCP is one presentation of it (ADR-0001).
        var result = Types.InAssembly(typeof(Infrastructure.DependencyInjection).Assembly)
            .That().ResideInNamespace("UcpIntegrator.Infrastructure.Connectors")
            .ShouldNot().HaveDependencyOnAny("UcpIntegrator.Application.Ucp", "UcpIntegrator.Application.Checkout", "UcpIntegrator.Application.Carts")
            .GetResult();

        result.IsSuccessful.Should().BeTrue("these connector types depend on UCP: {0}", string.Join(", ", result.FailingTypeNames ?? []));
    }

    [Fact]
    public void Domain_AssemblyReferencesOnlyBuildingBlocks()
    {
        var projectReferences = DomainAssembly.GetReferencedAssemblies()
            .Select(a => a.Name)
            .Where(n => n?.StartsWith("UcpIntegrator.", StringComparison.Ordinal) == true);

        projectReferences.Should().BeSubsetOf(["UcpIntegrator.BuildingBlocks"]);
    }

    private static void AssertNoDependency(Assembly assembly, params string[] forbidden)
    {
        var result = Types.InAssembly(assembly)
            .ShouldNot()
            .HaveDependencyOnAny(forbidden)
            .GetResult();

        result.IsSuccessful.Should().BeTrue(
            "{0} must not depend on {1}, but these types do: {2}",
            assembly.GetName().Name,
            string.Join(", ", forbidden),
            string.Join(", ", result.FailingTypeNames ?? []));
    }
}
