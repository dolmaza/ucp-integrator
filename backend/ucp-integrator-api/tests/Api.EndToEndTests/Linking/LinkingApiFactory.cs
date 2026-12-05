using System.Collections.Concurrent;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using UcpIntegrator.Api.EndToEndTests.Ucp;
using UcpIntegrator.Application.Abstractions.Identity;
using UcpIntegrator.Application.Abstractions.Sms;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Api.EndToEndTests.Linking;

/// <summary>
/// The gateway with identity linking wired for real: the buyer comes from the agent's bearer token, and texts land in
/// <see cref="Texts"/> instead of Brevo.
/// </summary>
public sealed class LinkingApiFactory : UcpApiFactory
{
    public CapturedTexts Texts { get; } = new();

    /// <summary>A browser: keeps cookies, does not follow redirects so each hop can be checked.</summary>
    public HttpClient CreateBrowser() =>
        CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true, AllowAutoRedirect = false });

    protected override void ConfigureDependencies(IWebHostBuilder builder)
    {
        base.ConfigureDependencies(builder);
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<ILinkedIdentityResolver>();
            services.RemoveAll<ISmsSender>();
            services.AddSingleton<ISmsSender>(Texts);
            ReAddResolver(services);
        });
    }

    /// <summary>The application's own resolver, which <see cref="UcpApiFactory"/> replaces with a test double.</summary>
    private static void ReAddResolver(IServiceCollection services)
    {
        var resolver = typeof(UcpIntegrator.Application.Linking.LinkedIdentityAuthenticator).Assembly
            .GetType("UcpIntegrator.Application.Linking.SessionLinkedIdentity", throwOnError: true)!;
        services.AddScoped(typeof(ILinkedIdentityResolver), resolver);
    }

    public sealed class CapturedTexts : ISmsSender
    {
        private readonly ConcurrentQueue<SmsMessage> _sent = new();

        public IReadOnlyCollection<SmsMessage> Sent => _sent;

        public SmsMessage Last => _sent.Last();

        public Task<bool> IsReadyAsync(CancellationToken cancellationToken) => Task.FromResult(true);

        public Task<Result<SmsReceipt>> SendAsync(SmsMessage message, CancellationToken cancellationToken)
        {
            _sent.Enqueue(message);
            return Task.FromResult<Result<SmsReceipt>>(new SmsReceipt("test-" + _sent.Count));
        }
    }
}

[CollectionDefinition(Name)]
public sealed class LinkingApiTestGroup : ICollectionFixture<LinkingApiFactory>
{
    public const string Name = "ucp-linking";
}
