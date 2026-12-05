namespace UcpIntegrator.Application.Ucp.Http;

/// <summary>
/// An RFC 8941 item or inner list with its parameters. <see cref="Value"/> is a <see cref="string"/>,
/// <see cref="SfToken"/>, <see cref="long"/>, <see cref="decimal"/>, <see cref="bool"/>, <see cref="byte"/> array, or,
/// for an inner list, an <see cref="IReadOnlyList{T}"/> of <see cref="SfItem"/>.
/// </summary>
public sealed record SfItem(object Value, IReadOnlyDictionary<string, object> Parameters)
{
    private static readonly IReadOnlyDictionary<string, object> NoParameters = new OrderedDictionary<string, object>(StringComparer.Ordinal);

    public SfItem(object value)
        : this(value, NoParameters)
    {
    }

    public IReadOnlyList<SfItem>? InnerList => Value as IReadOnlyList<SfItem>;

    public string? Text => Value as string;

    public T? Parameter<T>(string name)
        where T : class => Parameters.TryGetValue(name, out var value) ? value as T : null;

    public long? IntegerParameter(string name) => Parameters.TryGetValue(name, out var value) && value is long number ? number : null;

    /// <summary>A string or token parameter's text.</summary>
    public string? TextParameter(string name) => Parameters.TryGetValue(name, out var value)
        ? value switch { string text => text, SfToken token => token.Value, _ => null }
        : null;
}
