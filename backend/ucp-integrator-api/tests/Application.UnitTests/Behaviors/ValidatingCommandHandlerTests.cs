using UcpIntegrator.Application.Abstractions.Monitoring;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using UcpIntegrator.Application.Abstractions.Linking;
using UcpIntegrator.Application.Abstractions.Sms;
using UcpIntegrator.Domain.Linking;
using UcpIntegrator.Application.Abstractions.Orders;
using UcpIntegrator.Application.Abstractions.Webhooks;
using UcpIntegrator.Application.Orders;
using UcpIntegrator.Application.Webhooks;
using UcpIntegrator.Domain.Orders;
using UcpIntegrator.Domain.Webhooks;
using UcpIntegrator.Application.Checkout;
using UcpIntegrator.Domain.Payments;
using UcpIntegrator.Application.Abstractions.Agents;
using UcpIntegrator.Application.Abstractions.Caching;
using UcpIntegrator.Application.Abstractions.Commerce;
using UcpIntegrator.Application.Abstractions.Connectors;
using UcpIntegrator.Application.Abstractions.Identity;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Persistence;
using UcpIntegrator.Application.Abstractions.Security;
using UcpIntegrator.Application.Abstractions.Settings;
using UcpIntegrator.Application.Abstractions.Ucp;
using UcpIntegrator.Application.Auth.Commands.Login;
using UcpIntegrator.Application.Auth.Dtos;
using UcpIntegrator.Application.SigningKeys;
using UcpIntegrator.Application.Ucp;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Agents;
using UcpIntegrator.Domain.Carts;
using UcpIntegrator.Domain.Checkout;
using UcpIntegrator.Domain.Connectors;
using UcpIntegrator.Domain.Security;
using UcpIntegrator.Domain.Shipping;
using UcpIntegrator.Domain.SigningKeys;
using UcpIntegrator.Domain.Store;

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
        _identity.Setup(i => i.AuthenticateAsync("a@local.dev", "secret", null, It.IsAny<CancellationToken>()))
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
        .AddSingleton(Mock.Of<IConnectorRepository>())
        .AddSingleton(Mock.Of<IConnectorReadService>())
        .AddSingleton(Mock.Of<IConnectorTemplates>())
        .AddSingleton(Mock.Of<IDefinitionSyntaxChecker>())
        .AddSingleton(Mock.Of<IOperationExecutor>())
        .AddSingleton(Mock.Of<ISampleInputRenderer>())
        .AddSingleton(Mock.Of<ITestRunStore>())
        .AddSingleton(Mock.Of<IUnitOfWork>())
        .AddSingleton(Mock.Of<IKeyVault>())
        .AddSingleton(Mock.Of<IPlatformProfileFetcher>())
        .AddSingleton(Mock.Of<IActiveConnector>())
        .AddSingleton(Mock.Of<ICacheStore>())
        .AddSingleton(Mock.Of<ISettingsReadService>())
        .AddSingleton(Mock.Of<IStoreSettingsRepository>())
        .AddSingleton(Mock.Of<IShippingRuleSetRepository>())
        .AddSingleton(Mock.Of<ICheckoutSessionRepository>())
        .AddSingleton(Mock.Of<ICompletionAudit>())
        .AddSingleton(Mock.Of<IAdminActionLog>())
        .AddSingleton(Mock.Of<IMasterKeyRotation>())
        .AddSingleton(Mock.Of<UcpIntegrator.Application.Abstractions.Privacy.IShopperData>())
        .AddSingleton(Mock.Of<ICartSessionRepository>())
        .AddSingleton(Mock.Of<IJwkSignatureVerifier>())
        .AddSingleton(Mock.Of<ISigningKeyProvider>())
        .AddSingleton(Mock.Of<ISigningKeyMaterial>())
        .AddSingleton(Mock.Of<ISigningKeyRepository>())
        .AddSingleton(Mock.Of<ISigningKeyReadService>())
        .AddSingleton(Mock.Of<ISecurityPolicyRepository>())
        .AddSingleton(Mock.Of<ISecurityPolicySource>())
        .AddSingleton(Mock.Of<IAgentRepository>())
        .AddSingleton(Mock.Of<IAgentReadService>())
        .AddSingleton(Mock.Of<IAgentDirectory>())
        .AddSingleton(Mock.Of<IAgentRateLimiter>())
        .AddSingleton(Mock.Of<IPaymentSettingsRepository>())
        .AddSingleton(Mock.Of<IOrderSnapshotStore>())
        .AddSingleton(Mock.Of<IOrderRepository>())
        .AddSingleton(Mock.Of<IOrderPollCursorStore>())
        .AddSingleton(Mock.Of<IPlatformWebhookVerifier>())
        .AddSingleton(Mock.Of<IOutbox>())
        .AddSingleton(Mock.Of<IWebhookDeliveryRepository>())
        .AddSingleton(Mock.Of<IWebhookPayloadStore>())
        .AddSingleton(Mock.Of<IMonitoringReadService>())
        .AddSingleton(Mock.Of<IAuditReadService>())
        .AddSingleton(Mock.Of<IAuditRevealer>())
        .AddSingleton(Mock.Of<IWebhookDeliveryReadService>())
        .AddSingleton(Mock.Of<IWebhookSender>())
        .AddSingleton(Mock.Of<IIdentityLinkingSettingsRepository>())
        .AddSingleton(Mock.Of<IOAuthClientRepository>())
        .AddSingleton(Mock.Of<IAuthorizationRequestRepository>())
        .AddSingleton(Mock.Of<IIdentityLinkRepository>())
        .AddSingleton(Mock.Of<IIdentityLinkReadService>())
        .AddSingleton(Mock.Of<IOAuthTokenStore>())
        .AddSingleton(Mock.Of<IPhoneThrottle>())
        .AddSingleton(Mock.Of<ILinkingProtector>())
        .AddSingleton(Mock.Of<ISmsSender>())
        .AddSingleton(Mock.Of<UcpIntegrator.Application.Abstractions.Email.IEmailSender>())
        .AddSingleton(Options.Create(new OrderOptions()))
        .AddSingleton(Options.Create(new WebhookOptions()))
        .AddSingleton(Options.Create(new SigningKeyOptions()))
        .AddSingleton(Options.Create(new UcpOptions()))
        .AddSingleton(TimeProvider.System)
        .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>))
        .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
}
