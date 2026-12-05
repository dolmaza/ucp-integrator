using System.Text.Json;
using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Abstractions.Connectors;
using UcpIntegrator.Domain.Connectors.Definitions;
using UcpIntegrator.Infrastructure.Connectors.Persistence;

namespace UcpIntegrator.Infrastructure.Connectors.Templates;

/// <summary>Templates shipped in the image as JSON resources (<c>Connectors/Templates/*.json</c>).</summary>
internal sealed class EmbeddedConnectorTemplates(IOptions<ConnectorTemplateOptions> options) : IConnectorTemplates
{
    private const string MockShopUrlPlaceholder = "${MOCK_SHOP_URL}";
    private const string WooCommerceUrlPlaceholder = "${WOOCOMMERCE_URL}";

    private readonly Lazy<IReadOnlyList<ConnectorTemplate>> _templates = new(() => Load(options.Value));

    public IReadOnlyList<ConnectorTemplate> List() => _templates.Value;

    public ConnectorTemplate? Find(string key) => _templates.Value.SingleOrDefault(t => t.Key == key);

    private static IReadOnlyList<ConnectorTemplate> Load(ConnectorTemplateOptions options)
    {
        var assembly = typeof(EmbeddedConnectorTemplates).Assembly;
        return
        [
            .. assembly.GetManifestResourceNames()
                .Where(n => n.Contains(".Connectors.Templates.", StringComparison.Ordinal) && n.EndsWith(".json", StringComparison.Ordinal))
                .Order(StringComparer.Ordinal)
                .Select(name =>
                {
                    using var reader = new StreamReader(assembly.GetManifestResourceStream(name)!);
                    var json = reader.ReadToEnd()
                        .Replace(MockShopUrlPlaceholder, options.MockShopBaseUrl.TrimEnd('/'), StringComparison.Ordinal)
                        .Replace(WooCommerceUrlPlaceholder, options.WooCommerceBaseUrl.TrimEnd('/'), StringComparison.Ordinal);
                    var file = JsonSerializer.Deserialize<TemplateFile>(json, ConnectorJson.Options)!;
                    return new ConnectorTemplate(file.Key, file.Name, file.Description, file.Definition);
                }),
        ];
    }

    private sealed record TemplateFile(string Key, string Name, string Description, ConnectorDefinition Definition);
}
