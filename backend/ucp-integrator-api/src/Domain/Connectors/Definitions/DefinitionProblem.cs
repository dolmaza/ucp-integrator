namespace UcpIntegrator.Domain.Connectors.Definitions;

/// <param name="Location">JSON Pointer (RFC 6901) into the definition, so an editor can show the problem in place.</param>
public sealed record DefinitionProblem(string Location, string Message);
