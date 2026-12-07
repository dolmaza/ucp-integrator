using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using UcpIntegrator.Infrastructure.Persistence;
using UcpIntegrator.Infrastructure.Security.KeyVault;

namespace UcpIntegrator.Infrastructure.IntegrationTests.Security;

[Collection(PostgresTestGroup.Name)]
public sealed class LocalKeyVaultTests(PostgresDatabase database) : IAsyncLifetime
{
    private static readonly string MasterKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    public Task InitializeAsync() => database.ResetAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Set_ThenGet_ReturnsTheValue()
    {
        await using var db = database.CreateDb();
        var vault = CreateVault(db);

        await vault.SetSecretAsync("shop-key", "value-1", CancellationToken.None);
        await vault.SetSecretAsync("shop-key", "value-2", CancellationToken.None);

        (await vault.GetSecretAsync("shop-key", CancellationToken.None)).Should().Be("value-2");
        (await vault.GetSecretAsync("other", CancellationToken.None)).Should().BeNull();
    }

    [Fact]
    public async Task Set_StoresOnlyCiphertext()
    {
        await using var db = database.CreateDb();
        await CreateVault(db).SetSecretAsync("shop-key", "plain-text-secret", CancellationToken.None);

        var stored = await db.VaultSecrets.AsNoTracking().SingleAsync();

        Encoding.UTF8.GetString(stored.Ciphertext).Should().NotContain("plain-text-secret");
        stored.Nonce.Should().HaveCount(12);
        stored.Tag.Should().HaveCount(16);
    }

    [Fact]
    public async Task Get_WithAnotherMasterKey_ReturnsNothing()
    {
        await using var db = database.CreateDb();
        await CreateVault(db).SetSecretAsync("shop-key", "value", CancellationToken.None);

        var other = CreateVault(db, Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));

        (await other.GetSecretAsync("shop-key", CancellationToken.None)).Should().BeNull();
    }

    [Fact]
    public async Task Get_SecretMovedToAnotherName_ReturnsNothing()
    {
        await using (var db = database.CreateDb())
        {
            await CreateVault(db).SetSecretAsync("a", "value", CancellationToken.None);
        }

        await using (var db = database.CreateDb())
        {
            var row = await db.VaultSecrets.AsNoTracking().SingleAsync();
            db.VaultSecrets.Add(new VaultSecret { Name = "b", Nonce = row.Nonce, Ciphertext = row.Ciphertext, Tag = row.Tag, UpdatedAt = row.UpdatedAt });
            await db.SaveChangesAsync();
        }

        await using var reader = database.CreateDb();
        (await CreateVault(reader).GetSecretAsync("b", CancellationToken.None)).Should().BeNull();
    }

    [Fact]
    public async Task ListAndDelete_WorkByName()
    {
        await using var db = database.CreateDb();
        var vault = CreateVault(db);
        await vault.SetSecretAsync("b-key", "1", CancellationToken.None);
        await vault.SetSecretAsync("a-key", "2", CancellationToken.None);

        (await vault.ListSecretsAsync(CancellationToken.None)).Select(s => s.Name).Should().Equal("a-key", "b-key");
        (await vault.DeleteSecretAsync("a-key", CancellationToken.None)).Should().BeTrue();
        (await vault.DeleteSecretAsync("a-key", CancellationToken.None)).Should().BeFalse();
        (await vault.ListSecretsAsync(CancellationToken.None)).Select(s => s.Name).Should().Equal("b-key");
    }

    [Fact]
    public async Task ReservedNames_AreInvisibleToTheCredentialVault()
    {
        await using var db = database.CreateDb();
        var store = CreateStore(db);
        await store.SetAsync("system:signing-key:abc", "private"u8.ToArray(), CancellationToken.None);
        var vault = CreateVault(db);

        (await vault.GetSecretAsync("system:signing-key:abc", CancellationToken.None)).Should().BeNull();
        (await vault.ListSecretsAsync(CancellationToken.None)).Should().BeEmpty();
        (await vault.DeleteSecretAsync("system:signing-key:abc", CancellationToken.None)).Should().BeFalse();
        await vault.Invoking(v => v.SetSecretAsync("system:signing-key:abc", "x", CancellationToken.None)).Should().ThrowAsync<ArgumentException>();
        (await store.GetAsync("system:signing-key:abc", CancellationToken.None)).Should().Equal("private"u8.ToArray());
    }

    private static LocalKeyVault CreateVault(UcpIntegratorDbContext db, string? masterKey = null) => new(CreateStore(db, masterKey));

    private static VaultStore CreateStore(UcpIntegratorDbContext db, string? masterKey = null, params string[] previous) => new(
        db,
        new MasterKeyRing(
            Options.Create(new KeyVaultOptions { MasterKey = masterKey ?? MasterKey, PreviousMasterKeys = previous }),
            new HostingEnvironment { EnvironmentName = Environments.Production }),
        TimeProvider.System,
        NullLogger<VaultStore>.Instance);

    private sealed class HostingEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Production;

        public string ApplicationName { get; set; } = "tests";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
    }
}
