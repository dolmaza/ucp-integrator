using System.Reflection;
using UcpIntegrator.Application.Abstractions.Messaging;

namespace UcpIntegrator.Infrastructure.Messaging;

/// <summary>Every integration message the Application declares, by the name it travels under.</summary>
internal static class MessageTypes
{
    private static readonly Dictionary<string, Type> ByName = typeof(IIntegrationMessage).Assembly.DefinedTypes
        .Where(t => t is { IsAbstract: false, IsInterface: false } && t.ImplementedInterfaces.Contains(typeof(IIntegrationMessage)))
        .ToDictionary(
            t => (string)t.GetProperty(nameof(IIntegrationMessage.MessageType), BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!,
            t => t.AsType(),
            StringComparer.Ordinal);

    public static Type? Find(string? name) => name is null ? null : ByName.GetValueOrDefault(name);
}
