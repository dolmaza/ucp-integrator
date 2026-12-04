namespace UcpIntegrator.Application.Connectors.Testing;

public enum TestRunKind
{
    /// <summary>Every defined operation in contract order; passing all of them marks a draft Tested.</summary>
    Full,

    /// <summary>One operation, while editing it; never changes the version's status.</summary>
    Operation,
}
