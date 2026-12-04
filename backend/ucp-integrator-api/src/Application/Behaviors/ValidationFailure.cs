using FluentValidation;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Behaviors;

internal static class ValidationFailure
{
    public const string Code = "Validation.Failed";

    public static async Task<Error?> ValidateAsync<T>(
        IEnumerable<IValidator<T>> validators, T instance, CancellationToken cancellationToken)
    {
        var context = new ValidationContext<T>(instance);
        var failures = new List<FluentValidation.Results.ValidationFailure>();

        foreach (var validator in validators)
        {
            var result = await validator.ValidateAsync(context, cancellationToken);
            failures.AddRange(result.Errors);
        }

        return failures is []
            ? null
            : Error.Validation(Code, string.Join(" ", failures.Select(f => f.ErrorMessage).Distinct()));
    }
}
