using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.SigningKeys.Commands.EnsureActiveSigningKey;

namespace UcpIntegrator.Infrastructure.Security.SigningKeys;

/// <summary>Generates the first signing key on start, after the database is migrated, so the profile always publishes one.</summary>
internal sealed partial class SigningKeyBootstrapper(IServiceScopeFactory scopes, ILogger<SigningKeyBootstrapper> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var ensured = await scope.ServiceProvider.GetRequiredService<ICommandHandler<EnsureActiveSigningKeyCommand>>()
            .HandleAsync(new EnsureActiveSigningKeyCommand(), cancellationToken);
        if (ensured.IsFailure)
        {
            LogFailed(logger, ensured.Error.Message);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Error, Message = "No signing key could be generated on start; responses go out unsigned until one is rotated in: {Detail}")]
    private static partial void LogFailed(ILogger logger, string detail);
}
