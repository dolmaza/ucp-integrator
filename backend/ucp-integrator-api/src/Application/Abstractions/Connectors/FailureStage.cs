namespace UcpIntegrator.Application.Abstractions.Connectors;

/// <summary>Where an operation failed, so the mapping editor can point at the part to fix.</summary>
public enum FailureStage
{
    /// <summary>The definition can't run as configured (a missing secret, an operation that isn't defined).</summary>
    Configuration,

    /// <summary>The test's sample input didn't render or doesn't fit the operation's input contract.</summary>
    Input,

    /// <summary>A request template failed, or the URL left the connector's allowed URLs.</summary>
    Request,

    /// <summary>No HTTP answer: timeout, refused connection, blocked address.</summary>
    Transport,

    /// <summary>The platform answered with an error, translated by the error rules.</summary>
    Platform,

    /// <summary>The response could not be mapped (bad JSON, failing JSONPath or template).</summary>
    Mapping,

    /// <summary>The mapped output doesn't fit the canonical contract (missing or mistyped fields).</summary>
    Contract,
}
