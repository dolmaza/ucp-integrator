using Moq;
using Microsoft.Extensions.Logging.Abstractions;
using UcpIntegrator.Application.Abstractions.Identity;
using UcpIntegrator.Application.Abstractions.Monitoring;
using UcpIntegrator.Application.Behaviors;
using UcpIntegrator.Application.Secrets.Commands.SetSecret;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.UnitTests.Behaviors;

/// <summary>Security review M7: every attempt at an admin action is written down, and the log never carries a secret.</summary>
public sealed class AdminActionRecorderTests
{
    private static readonly Guid Admin = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

    private readonly Mock<IAdminActionLog> _log = new();
    private readonly List<AdminActionEntry> _entries = [];

    public AdminActionRecorderTests() =>
        _log.Setup(l => l.RecordAsync(It.IsAny<AdminActionEntry>(), It.IsAny<CancellationToken>()))
            .Callback<AdminActionEntry, CancellationToken>((entry, _) => _entries.Add(entry))
            .Returns(Task.CompletedTask);

    [Fact]
    public async Task ASuccessfulAction_IsRecorded_WithWhoWhereAndWhat_AndWithoutTheSecret()
    {
        var command = new SetSecretCommand("shop-key", "the-secret-value", ["shop.example"]);

        var result = await Recorder().RunAsync(command, () => Task.FromResult(Result.Success()));

        result.IsSuccess.Should().BeTrue();
        var entry = _entries.Should().ContainSingle().Subject;
        entry.Should().BeEquivalentTo(new { OccurredAt = Now, AdminId = (Guid?)Admin, ClientAddress = "203.0.113.7", Action = "secret.set", Target = "shop-key", Succeeded = true });
        entry.DetailsJson.Should().Contain("\"valueChanged\":true").And.Contain("shop.example").And.NotContain("the-secret-value");
    }

    [Fact]
    public async Task AFailedAction_IsRecordedWithItsErrorCode()
    {
        var failure = Error.Failure("Secrets.Invalid", "No.");

        await Recorder().RunAsync(new SetSecretCommand("shop-key", null), () => Task.FromResult(Result.Failure(failure)));

        _entries.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Succeeded = false, ErrorCode = "Secrets.Invalid" });
    }

    [Fact]
    public async Task AnActionThatThrows_IsRecordedAsFailed_AndStillThrows()
    {
        var run = () => Recorder().RunAsync<Result>(new SetSecretCommand("shop-key", "v"), () => throw new InvalidOperationException("boom"));

        await run.Should().ThrowAsync<InvalidOperationException>();
        _entries.Should().ContainSingle().Which.Succeeded.Should().BeFalse();
    }

    [Fact]
    public async Task ACommandThatIsNotAnAdminAction_IsNotRecorded()
    {
        await Recorder().RunAsync(new object(), () => Task.FromResult(Result.Success()));

        _entries.Should().BeEmpty();
    }

    [Fact]
    public async Task ALogThatCannotBeWritten_DoesNotChangeTheActionsAnswer()
    {
        _log.Setup(l => l.RecordAsync(It.IsAny<AdminActionEntry>(), It.IsAny<CancellationToken>())).ThrowsAsync(new TimeoutException());

        var result = await Recorder().RunAsync(new SetSecretCommand("shop-key", "v"), () => Task.FromResult(Result.Success()));

        result.IsSuccess.Should().BeTrue("the change has already been made");
    }

    private AdminActionRecorder Recorder() => new(
        _log.Object, Mock.Of<ICurrentUser>(u => u.Id == Admin && u.ClientAddress == "203.0.113.7"), new FixedClock(), NullLogger<AdminActionRecorder>.Instance);

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
