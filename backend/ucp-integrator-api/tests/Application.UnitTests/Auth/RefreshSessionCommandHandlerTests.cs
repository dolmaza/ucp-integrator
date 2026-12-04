using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using UcpIntegrator.Application.Abstractions.Identity;
using UcpIntegrator.Application.Auth;
using UcpIntegrator.Application.Auth.Commands.RefreshSession;

namespace UcpIntegrator.Application.UnitTests.Auth;

public sealed class RefreshSessionCommandHandlerTests
{
    private static readonly AdminAccount Account = new(Guid.NewGuid(), "a@local.dev", ["Admin"], MustChangePassword: false);

    private readonly Mock<IRefreshTokenStore> _store = new();
    private readonly Mock<IIdentityService> _identity = new();
    private readonly Mock<IAccessTokenIssuer> _accessTokens = new();

    public RefreshSessionCommandHandlerTests()
    {
        _accessTokens.Setup(i => i.Issue(It.IsAny<AdminAccount>())).Returns(new IssuedToken("access", DateTimeOffset.UnixEpoch));
        _store.Setup(s => s.IssueAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new IssuedToken("next-refresh", DateTimeOffset.UnixEpoch));
    }

    [Fact]
    public async Task Redeemed_IssuesNextTokenInTheSameFamily()
    {
        var familyId = Guid.NewGuid();
        _store.Setup(s => s.RedeemAsync("raw", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RefreshTokenRedemption.Redeemed(Account.Id, familyId));
        _identity.Setup(i => i.FindByIdAsync(Account.Id, It.IsAny<CancellationToken>())).ReturnsAsync(Account);

        var result = await CreateHandler().HandleAsync(new RefreshSessionCommand("raw"), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.RefreshToken.Value.Should().Be("next-refresh");
        _store.Verify(s => s.IssueAsync(Account.Id, familyId, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Reused_RevokesTheFamilyAndFails()
    {
        var familyId = Guid.NewGuid();
        _store.Setup(s => s.RedeemAsync("raw", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RefreshTokenRedemption.Reused(Account.Id, familyId));

        var result = await CreateHandler().HandleAsync(new RefreshSessionCommand("raw"), CancellationToken.None);

        result.Error.Should().Be(AuthErrors.InvalidRefreshToken);
        _store.Verify(s => s.RevokeFamilyAsync(familyId, It.IsAny<CancellationToken>()), Times.Once);
        _store.Verify(s => s.IssueAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Redeemed_ForADeletedAccount_Fails()
    {
        _store.Setup(s => s.RedeemAsync("raw", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RefreshTokenRedemption.Redeemed(Account.Id, Guid.NewGuid()));

        var result = await CreateHandler().HandleAsync(new RefreshSessionCommand("raw"), CancellationToken.None);

        result.Error.Should().Be(AuthErrors.InvalidRefreshToken);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public async Task MissingToken_FailsWithoutTouchingTheStore(string raw)
    {
        var result = await CreateHandler().HandleAsync(new RefreshSessionCommand(raw), CancellationToken.None);

        result.Error.Should().Be(AuthErrors.InvalidRefreshToken);
        _store.VerifyNoOtherCalls();
    }

    private RefreshSessionCommandHandler CreateHandler() => new(
        _store.Object,
        _identity.Object,
        new SessionIssuer(_accessTokens.Object, _store.Object),
        NullLogger<RefreshSessionCommandHandler>.Instance);
}
