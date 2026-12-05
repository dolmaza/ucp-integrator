using System.Collections;
using System.Reflection;
using System.Text.Json;
using UcpIntegrator.Domain.Connectors.Definitions;

namespace UcpIntegrator.Application.Connectors.Canonical;

/// <summary>
/// Checks a response mapping against the canonical output model before anything runs: every mapped field must
/// exist, objects and lists must line up with the model, and required fields must be mapped.
/// </summary>
internal static class MappingContractChecker
{
    public static IEnumerable<DefinitionProblem> Check(FieldMapping mapping, Type outputType, params string[] at) =>
        CheckFields(mapping, outputType, at);

    private static IEnumerable<DefinitionProblem> CheckFields(FieldMapping mapping, Type type, string[] at)
    {
        var members = MembersOf(type);
        var fields = mapping.Fields ?? new Dictionary<string, FieldMapping>();

        foreach (var (name, child) in fields)
        {
            if (!members.TryGetValue(name, out var member))
            {
                yield return Problem($"'{name}' is not a field of {Describe(type)}. Its fields are: {string.Join(", ", members.Keys)}.", [.. at, "fields", name]);
                continue;
            }

            foreach (var problem in CheckValue(child, member.Type, [.. at, "fields", name]))
            {
                yield return problem;
            }
        }

        var unmapped = members.Where(m => m.Value.Required && !fields.ContainsKey(m.Key)).Select(m => m.Key).ToList();
        if (unmapped.Count > 0)
        {
            yield return Problem($"Map the required field{(unmapped.Count > 1 ? "s" : string.Empty)} {string.Join(", ", unmapped)}.", at);
        }
    }

    private static IEnumerable<DefinitionProblem> CheckValue(FieldMapping mapping, Type type, string[] at)
    {
        var target = Nullable.GetUnderlyingType(type) ?? type;
        var element = ElementTypeOf(target);

        switch (mapping.DetermineShape())
        {
            case FieldMappingShape.Fields when element is not null || !IsModel(target):
                return [Problem($"{Describe(target)} is not an object; map it as a value{(element is null ? string.Empty : " or a list")}.", at)];
            case FieldMappingShape.Fields:
                return CheckFields(mapping, target, at);
            case FieldMappingShape.List when element is null:
                return [Problem($"{Describe(target)} is not a list.", at)];
            case FieldMappingShape.List when mapping.Items is { } items:
                return IsModel(element) && items.DetermineShape() == FieldMappingShape.Fields
                    ? CheckFields(items, element, [.. at, "items"])
                    : CheckValue(items, element, [.. at, "items"]);
            default:
                return [];
        }
    }

    private static Dictionary<string, (Type Type, bool Required)> MembersOf(Type type)
    {
        var parameters = type.GetConstructors().MaxBy(c => c.GetParameters().Length)?.GetParameters() ?? [];
        return type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.Name != "EqualityContract")
            .ToDictionary(
                p => JsonNamingPolicy.CamelCase.ConvertName(p.Name),
                p => (p.PropertyType, parameters.Any(c => c.Name == p.Name && !c.HasDefaultValue)),
                StringComparer.Ordinal);
    }

    private static Type? ElementTypeOf(Type type) =>
        type != typeof(string) && type.IsGenericType && typeof(IEnumerable).IsAssignableFrom(type)
            ? type.GetGenericArguments()[0]
            : null;

    private static bool IsModel(Type type) => type.IsClass && type != typeof(string) && !typeof(IEnumerable).IsAssignableFrom(type);

    private static string Describe(Type type) => ElementTypeOf(type) is { } element ? $"a list of {Describe(element)}" : type.Name;

    private static DefinitionProblem Problem(string message, IEnumerable<string> at) => new(DefinitionPointer.Of(at), message);
}
