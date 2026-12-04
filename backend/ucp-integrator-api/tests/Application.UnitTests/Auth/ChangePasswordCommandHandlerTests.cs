using Moq;
using UcpIntegrator.Application.Abstractions.Identity;
using UcpIntegrator.Application.Auth;
using UcpIntegrator.Application.Auth.Commands.ChangePassword;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.UnitTests.Auth;

public sealed class ChangePasswordCommandHandlerTests
{
    private static readonly Guid UserId = Guid.NewGuid();

    private readonly Mock<ICurrentUser> _currentUser = new();
    private readonly Mock<IIdentityService> _identity = new();
    private readonly Mock<IRefreshTokenStore> _store = new();
    private readonly Mock<IAccessTokenIssuer> _accessTokens = new();

    public ChangePasswordCommandHandlerTests()
    {
        _currentUser.SetupGet(u => u.Id).Returns(UserId);
        _accessTokens.Setup(i => i.Issue(It.IsAny<AdminAccount>())).Returns(new IssuedToken("access", DateTimeOffset.UnixEpoch));
        _store.Setup(s => s.IssueAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new IssuedToken("refresh", DateTimeOffset.UnixEpoch));
    }

    [Fact]
    public async Task Success_RevokesEverySessionBeforeIssuingAFreshOne()
    {
        var account = new AdminAccount(UserId, "a@local.dev", ["Admin"], MustChangePassword: false);
        _identity.Setup(i => i.ChangePasswordAsync(UserId, "old", "new", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success(account));
        var sequence = new MockSequence();
        _store.InSequence(sequence).Setup(s => s.RevokeAllForUserAsync(UserId, It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        _store.InSequence(sequence).Setup(s => s.IssueAsync(UserId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new IssuedToken("refresh", DateTimeOffset.UnixEpoch));

        var result = await CreateHandler().HandleAsync(new ChangePasswordCommand("old", "new"), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Profile.MustChangePassword.Should().BeFalse();
        _store.Verify(s => s.RevokeAllForUserAsync(UserId, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Failure_KeepsExistingSessions()
    {
        _identity.Setup(i => i.ChangePasswordAsync(UserId, "old", "new", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Failure<AdminAccount>(AuthErrors.IncorrectCurrentPassword));

        var result = await CreateHandler().HandleAsync(new ChangePasswordCommand("old", "new"), CancellationToken.None);

        result.Error.Should().Be(AuthErrors.IncorrectCurrentPassword);
        _store.Verify(s => s.RevokeAllForUserAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Anonymous_IsRejected()
    {
        _currentUser.SetupGet(u => u.Id).Returns((Guid?)null);

        var result = await CreateHandler().HandleAsync(new ChangePasswordCommand("old", "new"), CancellationToken.None);

        result.Error.Should().Be(AuthErrors.NotAuthenticated);
    }

    private ChangePasswordCommandHandler CreateHandler() => new(
        _currentUser.Object, _identity.Object, _store.Object, new SessionIssuer(_accessTokens.Object, _store.Object));
}
