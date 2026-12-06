using UcpIntegrator.Application.Abstractions.Monitoring;
using UcpIntegrator.Infrastructure.Monitoring;

namespace UcpIntegrator.Infrastructure.IntegrationTests.Monitoring;

public sealed class UpstreamCallRecorderTests
{
    [Fact]
    public async Task Drain_LosesNoCallCountedWhileItRuns()
    {
        const int Workers = 8;
        const int CallsEach = 20_000;
        var recorder = new UpstreamCallRecorder(TimeProvider.System);
        var drained = 0L;
        using var done = new CancellationTokenSource();

        var flusher = Task.Run(() =>
        {
            while (!done.IsCancellationRequested)
            {
                drained += recorder.Drain().Sum(row => (long)row.Calls);
            }
        });
        await Task.WhenAll(Enumerable.Range(0, Workers).Select(_ => Task.Run(() =>
        {
            for (var i = 0; i < CallsEach; i++)
            {
                recorder.Record("cart.get", UpstreamCallOutcome.Success, TimeSpan.FromMilliseconds(5));
            }
        })));
        await done.CancelAsync();
        await flusher;
        drained += recorder.Drain().Sum(row => (long)row.Calls);

        drained.Should().Be(Workers * CallsEach);
    }
}
