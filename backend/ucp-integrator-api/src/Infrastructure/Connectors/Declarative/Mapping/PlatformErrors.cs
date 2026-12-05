using UcpIntegrator.Application.Abstractions.Commerce;
using UcpIntegrator.Application.Abstractions.Connectors;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Connectors.Definitions;

namespace UcpIntegrator.Infrastructure.Connectors.Declarative.Mapping;

/// <summary>Turns connector failures into Application errors. Credential problems are the gateway's fault, not the caller's.</summary>
internal static class PlatformErrors
{
    public static string CodeFor(CanonicalErrorCode code) => PlatformErrorCodes.For(code);

    public static Error NotSupported(string operationKey) =>
        Error.Failure("Platform.OperationNotSupported", $"The connector does not support {operationKey}.");

    public static Error ContractViolation(string operationKey, string detail) =>
        Error.Failure("Platform.ContractViolation", $"{operationKey} returned data that doesn't fit the canonical contract: {detail}");

    public static Error From(OperationFailure failure)
    {
        if (failure.Stage != FailureStage.Platform || !Enum.TryParse<CanonicalErrorCode>(failure.Code, ignoreCase: true, out var code))
        {
            return Error.Failure($"Platform.{failure.Stage}", failure.Message);
        }

        return code switch
        {
            CanonicalErrorCode.NotFound => Error.NotFound(CodeFor(code), failure.Message),
            CanonicalErrorCode.InvalidInput or CanonicalErrorCode.DiscountInvalid => Error.Validation(CodeFor(code), failure.Message),
            CanonicalErrorCode.OutOfStock or CanonicalErrorCode.Conflict => Error.Conflict(CodeFor(code), failure.Message),
            _ => Error.Failure(CodeFor(code), failure.Message),
        };
    }
}
