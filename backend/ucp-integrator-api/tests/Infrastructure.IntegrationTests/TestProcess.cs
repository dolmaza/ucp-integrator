using System.Runtime.CompilerServices;

namespace UcpIntegrator.Infrastructure.IntegrationTests;

internal static class TestProcess
{
    /// <summary>
    /// Many test classes start at once, each with a stand-in HTTP server and containers, and several block a thread
    /// while they start. The thread pool adds threads only slowly, so the first requests of some tests waited behind
    /// that start-up for longer than the timeouts under test and failed at random. A higher floor lets them run.
    /// </summary>
    [ModuleInitializer]
    internal static void RaiseThreadPoolFloor() => ThreadPool.SetMinThreads(64, 64);
}
