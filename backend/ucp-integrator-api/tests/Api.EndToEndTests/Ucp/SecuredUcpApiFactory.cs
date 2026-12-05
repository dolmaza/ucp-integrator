using Microsoft.AspNetCore.Hosting;

namespace UcpIntegrator.Api.EndToEndTests.Ucp;

/// <summary>The gateway with the security policy's defaults: signed requests only, new agents held for approval.</summary>
public sealed class SecuredUcpApiFactory : UcpApiFactory
{
    protected override bool OpenToUnsignedAgents => false;

    protected override void ConfigureDependencies(IWebHostBuilder builder)
    {
        base.ConfigureDependencies(builder);

        // Every profile here shares one origin; tests that rotate keys each need their forced refresh.
        builder.UseSetting("Ucp:ProfileCacheMinTtl", "00:00:00");
    }
}
