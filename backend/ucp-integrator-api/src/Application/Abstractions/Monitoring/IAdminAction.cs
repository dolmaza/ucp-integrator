namespace UcpIntegrator.Application.Abstractions.Monitoring;

/// <summary>
/// A command that changes how the gateway is run, or who may run it (security review M7). Every attempt at one is
/// written to the admin action log with who made it, from where, and how it ended.
/// </summary>
public interface IAdminAction
{
    /// <summary>What is being done, in the log's words. It must never carry a secret: no password, key, token or secret value.</summary>
    AdminActionDescription Describe();
}

/// <param name="Action">A stable name, <c>area.verb</c>: <c>security_policy.update</c>.</param>
/// <param name="Target">What it acts on: an id, a name.</param>
/// <param name="Details">The settings that matter to someone reading the log later.</param>
public sealed record AdminActionDescription(string Action, string? Target = null, IReadOnlyDictionary<string, object?>? Details = null)
{
    public static AdminActionDescription Of(string action, object? target = null, params (string Name, object? Value)[] details) =>
        new(action, target?.ToString(), details.Length == 0 ? null : details.ToDictionary(d => d.Name, d => d.Value, StringComparer.Ordinal));
}

/// <summary>One attempt at an admin action, as it is stored.</summary>
public sealed record AdminActionEntry(
    DateTimeOffset OccurredAt, Guid? AdminId, string? ClientAddress, string Action, string? Target, string? DetailsJson, bool Succeeded, string? ErrorCode);

/// <summary>One attempt as the console reads it; the email is the account's current one, null once the account is gone.</summary>
public sealed record AdminActionDto(
    Guid Id, DateTimeOffset OccurredAt, Guid? AdminId, string? AdminEmail, string? ClientAddress, string Action, string? Target, string? Details,
    bool Succeeded, string? ErrorCode);

/// <summary>The admin action log: written once, never changed (the table refuses updates and deletes).</summary>
public interface IAdminActionLog
{
    Task RecordAsync(AdminActionEntry entry, CancellationToken cancellationToken);

    /// <summary>Newest first; <paramref name="before"/> is the last id of the previous page.</summary>
    Task<IReadOnlyList<AdminActionDto>> ListAsync(Guid? before, string? action, int limit, CancellationToken cancellationToken);
}
