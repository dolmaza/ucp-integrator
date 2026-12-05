using UcpIntegrator.Domain.SigningKeys;

namespace UcpIntegrator.Domain.UnitTests.SigningKeys;

public sealed class SigningKeyTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Grace = TimeSpan.FromDays(7);

    [Fact]
    public void ARetiredKey_StaysPublishedThroughItsGrace()
    {
        var key = SigningKey.Create("kid", "x", "y", Now);

        key.Retire(Now, Grace).IsSuccess.Should().BeTrue();

        key.Status.Should().Be(SigningKeyStatus.Retired);
        key.IsPublishedAt(Now.AddDays(6)).Should().BeTrue();
        key.IsPublishedAt(Now.AddDays(7)).Should().BeFalse();
        key.Retire(Now, Grace).Error.Should().Be(SigningKeyErrors.NotActive);
    }

    [Fact]
    public void Revoke_WithdrawsARetiredKeyAtOnce_ButNotTheActiveOne()
    {
        var key = SigningKey.Create("kid", "x", "y", Now);

        key.Revoke(Now).Error.Should().Be(SigningKeyErrors.ActiveCannotBeRevoked);
        key.Retire(Now, Grace);
        key.Revoke(Now.AddHours(1)).IsSuccess.Should().BeTrue();

        key.IsPublishedAt(Now.AddHours(1)).Should().BeFalse();
        key.Revoke(Now.AddHours(2)).IsSuccess.Should().BeTrue();
        key.RevokedAt.Should().Be(Now.AddHours(1));
    }
}
