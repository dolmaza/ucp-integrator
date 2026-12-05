namespace UcpIntegrator.Application.Abstractions.Monitoring;

/// <summary>A dashboard span and the bucket its series is cut into.</summary>
public sealed record MonitoringWindow(string Name, TimeSpan Span, TimeSpan Bucket)
{
    public static readonly MonitoringWindow Hour = new("1h", TimeSpan.FromHours(1), TimeSpan.FromMinutes(1));
    public static readonly MonitoringWindow Day = new("24h", TimeSpan.FromHours(24), TimeSpan.FromMinutes(30));
    public static readonly MonitoringWindow Week = new("7d", TimeSpan.FromDays(7), TimeSpan.FromHours(6));

    public static readonly IReadOnlyList<MonitoringWindow> All = [Hour, Day, Week];

    public static MonitoringWindow? Find(string? name) =>
        string.IsNullOrEmpty(name) ? Day : All.FirstOrDefault(w => string.Equals(w.Name, name, StringComparison.Ordinal));
}
