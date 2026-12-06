using System.Collections.Concurrent;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using UcpIntegrator.Api.EndToEndTests.Ucp;
using UcpIntegrator.Application.Abstractions.Email;
using UcpIntegrator.Application.Abstractions.Identity;
using UcpIntegrator.Application.Abstractions.Sms;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Api.EndToEndTests.Linking;

/// <summary>
/// The gateway with identity linking wired for real: the buyer comes from the agent's bearer token, and texts land in
/// <see cref="Texts"/> and emails in <see cref="Emails"/> instead of Brevo.
/// </summary>
public sealed class LinkingApiFactory : UcpApiFactory
{
    public CapturedTexts Texts { get; } = new();

    public CapturedEmails Emails { get; } = new();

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
            services.RemoveAll<IEmailSender>();
            services.AddSingleton<IEmailSender>(Emails);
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

    public sealed class CapturedEmails : IEmailSender
    {
        private readonly ConcurrentQueue<EmailMessage> _sent = new();

        public IReadOnlyCollection<EmailMessage> Sent => _sent;

        public EmailMessage Last => _sent.Last();

        /// <summary>The next email is refused, as when the provider is down.</summary>
        public bool FailNext { get; set; }

        public Task<bool> IsReadyAsync(CancellationToken cancellationToken) => Task.FromResult(true);

        public Task<Result<EmailReceipt>> SendAsync(EmailMessage message, CancellationToken cancellationToken)
        {
            if (FailNext)
            {
                FailNext = false;
                return Task.FromResult<Result<EmailReceipt>>(EmailErrors.Unavailable);
            }

            _sent.Enqueue(message);
            return Task.FromResult<Result<EmailReceipt>>(new EmailReceipt("test-" + _sent.Count));
        }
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
