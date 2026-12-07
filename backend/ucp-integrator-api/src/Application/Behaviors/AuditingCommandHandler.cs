using System.Text.Json;
using Microsoft.Extensions.Logging;
using UcpIntegrator.Application.Abstractions.Identity;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Monitoring;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Behaviors;

/// <summary>
/// Writes every attempt at an <see cref="IAdminAction"/> to the admin action log (security review M7), once the
/// handler has answered: who, from where, what, and whether it worked. Commands that are not admin actions pass through.
/// </summary>
internal sealed partial class AdminActionRecorder(IAdminActionLog log, ICurrentUser user, TimeProvider clock, ILogger<AdminActionRecorder> logger)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<TResult> RunAsync<TResult>(object command, Func<Task<TResult>> handle)
        where TResult : Result
    {
        if (command is not IAdminAction action)
        {
            return await handle();
        }

        TResult result;
        try
        {
            result = await handle();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            await RecordAsync(action, succeeded: false, "exception");
            throw;
        }

        await RecordAsync(action, result.IsSuccess, result.IsSuccess ? null : result.Error.Code);
        return result;
    }

    private async Task RecordAsync(IAdminAction action, bool succeeded, string? errorCode)
    {
        try
        {
            var description = action.Describe();
            var details = description.Details is { Count: > 0 } ? JsonSerializer.Serialize(description.Details, Json) : null;

            // Not the request's token: an admin who closes the tab after the change must still be in the log.
            await log.RecordAsync(
                new AdminActionEntry(clock.GetUtcNow(), user.Id, user.ClientAddress, description.Action, description.Target, details, succeeded, errorCode),
                CancellationToken.None);
        }
#pragma warning disable CA1031 // The action has already run: a log that cannot be written must not turn its answer into an error.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogFailed(logger, action.GetType().Name, exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "An admin action ({Action}) could not be written to the admin action log.")]
    private static partial void LogFailed(ILogger logger, string action, Exception exception);
}

internal sealed class AuditingCommandHandler<TCommand>(ICommandHandler<TCommand> inner, AdminActionRecorder recorder) : ICommandHandler<TCommand>
{
    public Task<Result> HandleAsync(TCommand command, CancellationToken cancellationToken) =>
        recorder.RunAsync(command!, () => inner.HandleAsync(command, cancellationToken));
}

internal sealed class AuditingCommandHandler<TCommand, TResponse>(ICommandHandler<TCommand, TResponse> inner, AdminActionRecorder recorder)
    : ICommandHandler<TCommand, TResponse>
{
    public Task<Result<TResponse>> HandleAsync(TCommand command, CancellationToken cancellationToken) =>
        recorder.RunAsync(command!, () => inner.HandleAsync(command, cancellationToken));
}
