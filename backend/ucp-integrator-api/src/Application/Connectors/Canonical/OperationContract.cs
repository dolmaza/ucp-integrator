using UcpIntegrator.Domain.Connectors.Operations;

namespace UcpIntegrator.Application.Connectors.Canonical;

/// <param name="DefaultSampleInput">The sample input a test uses when the definition gives none (Scriban over JSON).</param>
public sealed record OperationContract(OperationDescriptor Descriptor, Type InputType, Type OutputType, string DefaultSampleInput)
{
    public string Key => Descriptor.Key;

    /// <summary>The name later sample inputs use to reach this operation's output: <c>results.cart_create</c>.</summary>
    public string ResultName => ResultNameOf(Key);

    public static string ResultNameOf(string operationKey) => operationKey.Replace('.', '_');
}
