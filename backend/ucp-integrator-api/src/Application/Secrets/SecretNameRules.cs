using FluentValidation;

namespace UcpIntegrator.Application.Secrets;

internal static class SecretNameRules
{
    public const string Pattern = "^[a-z0-9][a-z0-9._-]{0,63}$";

    public static IRuleBuilderOptions<T, string> MustBeSecretName<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty().Matches(Pattern)
            .WithMessage("Secret names use lower-case letters, digits, dots, dashes and underscores (at most 64).");
}
