using UcpIntegrator.Infrastructure.Connectors.Declarative.Templating;

namespace UcpIntegrator.Infrastructure.IntegrationTests.Connectors.Engine;

public sealed class ScribanSandboxTests
{
    private readonly ScribanSandbox _sandbox = new();

    [Fact]
    public void Render_FillsInGlobals()
    {
        var globals = TemplateScope.Empty.With("name", "Nino").ToGlobals();

        _sandbox.Render("Hello {{ name }}", globals, CancellationToken.None).Value.Should().Be("Hello Nino");
    }

    [Fact]
    public void Render_ReadsMissingMembersAsEmpty()
    {
        var globals = TemplateScope.Empty.With("input", ScriptValues.From(new System.Text.Json.Nodes.JsonObject())).ToGlobals();

        _sandbox.Render("[{{ input.buyer.fullName }}]", globals, CancellationToken.None).Value.Should().Be("[]");
    }

    [Fact]
    public void Render_ReportsSyntaxErrors()
    {
        var result = _sandbox.Render("{{ if }}", TemplateScope.Empty.ToGlobals(), CancellationToken.None);

        result.Error.Code.Should().Be(ScribanSandbox.SyntaxErrorCode);
    }

    [Theory]
    [InlineData("{{ include 'secrets' }}")]
    [InlineData("{{ object.eval '1 + 1' }}")]
    [InlineData("{{ object.eval_template '{{ 1 }}' }}")]
    public void Render_HasNoWayToLoadOrEvaluateOtherCode(string template)
    {
        _sandbox.Render(template, TemplateScope.Empty.ToGlobals(), CancellationToken.None).IsFailure.Should().BeTrue();
    }

    [Fact]
    public void Render_StopsRunawayLoops()
    {
        var result = _sandbox.Render("{{ for i in 1..1000000 }}x{{ end }}", TemplateScope.Empty.ToGlobals(), CancellationToken.None);

        result.Error.Code.Should().Be(ScribanSandbox.RuntimeErrorCode);
    }

    [Fact]
    public void Render_StopsEndlessLoops()
    {
        var result = _sandbox.Render("{{ while true }}{{ end }}", TemplateScope.Empty.ToGlobals(), CancellationToken.None);

        result.IsFailure.Should().BeTrue();
    }

    [Fact]
    public void Render_CapsOutputSize()
    {
        var result = _sandbox.Render("{{ 'x' | string.pad_left 100000000 }}", TemplateScope.Empty.ToGlobals(), CancellationToken.None);

        result.IsFailure.Should().BeTrue();
    }
}
