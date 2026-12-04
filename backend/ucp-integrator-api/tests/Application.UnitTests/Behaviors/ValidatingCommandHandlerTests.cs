using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using UcpIntegrator.Application.Abstractions.Identity;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Auth.Commands.Login;
using UcpIntegrator.Application.Auth.Dtos;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.UnitTests.Behaviors;

public sealed class ValidatingCommandHandlerTests
{
    private readonly Mock<IIdentityService> _identity = new();

    [Fact]
    public async Task InvalidCommand_ShortCircuitsWithValidationError()
    {
        using var provider = BuildProvider();
        await using var scope = provider.CreateAsyncScope();

        var handler = scope.ServiceProvider.GetRequiredService<ICommandHandler<LoginCommand, AuthSessionDto>>();
        var result = await handler.HandleAsync(new LoginCommand("not-an-email", ""), CancellationToken.None);

        result.Error.Type.Should().Be(ErrorType.Validation);
        _identity.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ValidCommand_ReachesTheHandler()
    {
        _identity.Setup(i => i.AuthenticateAsync("a@local.dev", "secret", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Failure<AdminAccount>(Error.Unauthorized("x", "y")));
        using var provider = BuildProvider();
        await using var scope = provider.CreateAsyncScope();

        var handler = scope.ServiceProvider.GetRequiredService<ICommandHandler<LoginCommand, AuthSessionDto>>();
        var result = await handler.HandleAsync(new LoginCommand("a@local.dev", "secret"), CancellationToken.None);

        result.Error.Code.Should().Be("x");
    }

    private ServiceProvider BuildProvider() => new ServiceCollection()
        .AddApplication()
        .AddSingleton(_identity.Object)
        .AddSingleton(Mock.Of<IAccessTokenIssuer>())
        .AddSingleton(Mock.Of<IRefreshTokenStore>())
        .AddSingleton(Mock.Of<ICurrentUser>())
        .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>))
        .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
}
