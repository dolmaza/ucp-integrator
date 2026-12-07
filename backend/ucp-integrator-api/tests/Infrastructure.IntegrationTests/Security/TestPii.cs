using System.Security.Cryptography;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using UcpIntegrator.Infrastructure.Security.KeyVault;
using UcpIntegrator.Infrastructure.Security.Pii;

namespace UcpIntegrator.Infrastructure.IntegrationTests.Security;

internal static class TestPii
{
    public static PiiProtector Create(string? masterKey = null, params string[] previous) => new(Ring(masterKey, previous));

    public static string NewKey() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    public static MasterKeyRing Ring(string? masterKey = null, params string[] previous) => new(
        Options.Create(new KeyVaultOptions { MasterKey = masterKey ?? NewKey(), PreviousMasterKeys = previous }),
        new ProductionEnvironment());

    private sealed class ProductionEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Production;

        public string ApplicationName { get; set; } = "tests";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
