using FluentValidation;
using Microsoft.Extensions.DependencyInjection.Extensions;
using UcpIntegrator.Application.Abstractions.Identity;
using Microsoft.Extensions.DependencyInjection;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Agents;
using UcpIntegrator.Application.Auth;
using UcpIntegrator.Application.Behaviors;
using UcpIntegrator.Application.Carts;
using UcpIntegrator.Application.Catalog;
using UcpIntegrator.Application.Checkout;
using UcpIntegrator.Application.Checkout.Commands.CompleteCheckout;
using UcpIntegrator.Application.Connectors.Diagnostics;
using UcpIntegrator.Application.Connectors.Testing;
using UcpIntegrator.Application.Linking;
using UcpIntegrator.Application.Ap2;
using UcpIntegrator.Application.Payments;
using UcpIntegrator.Application.SigningKeys;
using UcpIntegrator.Application.Orders;
using UcpIntegrator.Application.Store;
using UcpIntegrator.Application.Ucp.Negotiation;
using UcpIntegrator.Application.Ucp.Shopping;
using UcpIntegrator.Application.Ucp.Signatures;
using UcpIntegrator.Application.Webhooks;

namespace UcpIntegrator.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly, includeInternalTypes: true);
        services.AddScoped<SessionIssuer>();
        services.AddScoped<DefinitionDiagnostics>();
        services.AddScoped<TestRunner>();
        services.AddScoped<UcpNegotiator>();
        services.AddScoped<RequestSignatureVerifier>();
        services.AddScoped<ResponseSigner>();
        services.AddScoped<AgentAuthenticator>();
        services.AddScoped<AgentChanges>();
        services.AddScoped<SigningKeyRotation>();
        services.AddScoped<StoreSettingsProvider>();
        services.AddScoped<CatalogReader>();
        services.AddScoped<CartEditor>();
        services.AddScoped<FulfillmentQuoter>();
        services.AddScoped<CheckoutWorkflow>();
        services.AddScoped<CartWorkflow>();
        services.AddScoped<PaymentSettingsProvider>();
        services.AddScoped<MerchantAuthorization>();
        services.AddScoped<CheckoutMandateVerifier>();
        services.AddScoped<SavedCardGuard>();
        services.AddScoped<PaymentSettingsView>();
        services.AddScoped<OrderSynchronizer>();
        services.AddScoped<OrderPermalinks>();
        services.AddScoped<AgentWebhookTargets>();
        services.AddScoped<WebhookSigner>();
        services.AddScoped<IdentityLinkingSettingsProvider>();
        services.AddScoped<IdentityLinkingReadiness>();
        services.AddScoped<HostedSignIn>();
        services.AddScoped<OAuthTokenService>();
        services.AddScoped<LinkEmailNotifier>();
        services.AddScoped<LinkedIdentityAuthenticator>();
        services.AddSingleton<OAuthIssuer>();
        services.AddScoped<IdentityLinkingSettingsView>();
        services.AddScoped<OAuthClientLookup>();
        services.TryAddScoped<ILinkedIdentityResolver, SessionLinkedIdentity>();
        services.TryAddScoped<ISavedCardNotifier, SmsSavedCardNotifier>();

        return services
            .AddHandlers(typeof(ICommandHandler<>), typeof(ValidatingCommandHandler<>))
            .AddHandlers(typeof(ICommandHandler<,>), typeof(ValidatingCommandHandler<,>))
            .AddHandlers(typeof(IQueryHandler<,>), decorator: null)
            .AddHandlers(typeof(IDomainEventSubscriber<>), decorator: null)
            .AddHandlers(typeof(IMessageHandler<>), decorator: null);
    }

    private static IServiceCollection AddHandlers(this IServiceCollection services, Type handlerInterface, Type? decorator)
    {
        var registrations =
            from type in typeof(DependencyInjection).Assembly.DefinedTypes
            where type is { IsAbstract: false, IsInterface: false, IsGenericTypeDefinition: false }
                  && (decorator is null || !type.IsGenericType || type.GetGenericTypeDefinition() != decorator)
            from contract in type.ImplementedInterfaces
            where contract.IsGenericType && contract.GetGenericTypeDefinition() == handlerInterface
            select (Contract: contract, Implementation: type.AsType());

        foreach (var (contract, implementation) in registrations)
        {
            if (decorator is null)
            {
                services.AddScoped(contract, implementation);
                continue;
            }

            var decoratorType = decorator.MakeGenericType(contract.GenericTypeArguments);
            services.AddScoped(implementation);
            services.AddScoped(contract, sp => ActivatorUtilities.CreateInstance(
                sp, decoratorType, sp.GetRequiredService(implementation)));
        }

        return services;
    }
}
