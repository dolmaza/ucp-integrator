using UcpIntegrator.Application.Abstractions.Monitoring;
using UcpIntegrator.Application.Monitoring.Queries.GetMonitoringAlerts;

namespace UcpIntegrator.Application.UnitTests.Monitoring;

public sealed class MonitoringAlertsTests
{
    [Fact]
    public void Judge_QuietGateway_RaisesNothing()
    {
        GetMonitoringAlertsQueryHandler.Judge(new AlertSignals(500, 2, 300, 400, 3, 0), requireSignedRequests: true).Should().BeEmpty();
    }

    [Fact]
    public void Judge_EveryThresholdCrossed_RaisesEachAlert()
    {
        var alerts = GetMonitoringAlertsQueryHandler.Judge(new AlertSignals(100, 10, 2500, 50, 10, 3), requireSignedRequests: true);

        alerts.Select(a => (a.Code, a.Severity)).Should().Equal(
            ("gateway_errors", "critical"), ("upstream_failures", "critical"), ("dead_letters", "warning"), ("slow_responses", "warning"));
        alerts[0].Value.Should().BeApproximately(0.10, 1e-9);
        alerts[0].Threshold.Should().Be(0.05);
        alerts[2].Value.Should().Be(3);
    }

    [Fact]
    public void Judge_TooLittleTraffic_DoesNotAlertOnRates()
    {
        // Two failures out of three calls is noise, not an outage.
        GetMonitoringAlertsQueryHandler.Judge(new AlertSignals(3, 2, 5000, 2, 2, 0), requireSignedRequests: true).Should().BeEmpty();
    }

    [Fact]
    public void Judge_UnsignedRequestsAllowed_WarnsForAsLongAsTheyAre()
    {
        var alerts = GetMonitoringAlertsQueryHandler.Judge(new AlertSignals(500, 2, 300, 400, 3, 0), requireSignedRequests: false);

        alerts.Select(a => (a.Code, a.Severity)).Should().Equal(("unsigned_requests", "warning"));
    }

    [Theory]
    [InlineData(100, 200, null)]
    [InlineData(160, 200, "warning")]
    [InlineData(200, 200, "critical")]
    [InlineData(230, 200, "critical")]
    public void Judge_SignInTextsNearTheirHourlyLimit_Warn_AndAtItAreCritical(int sent, int limit, string? severity)
    {
        var alerts = GetMonitoringAlertsQueryHandler.Judge(new AlertSignals(500, 2, 300, 400, 3, 0), requireSignedRequests: true, new SmsBudget(sent, limit));

        alerts.Select(a => (a.Code, a.Severity)).Should().Equal(severity is null ? [] : [("sms_budget", severity)]);
        if (severity is not null)
        {
            alerts[0].Value.Should().Be(sent);
            alerts[0].Threshold.Should().Be(limit);
        }
    }
}
