using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using UcpIntegrator.Domain.Agents;
using UcpIntegrator.Domain.Linking;
using UcpIntegrator.Infrastructure.Linking;

namespace UcpIntegrator.Infrastructure.Persistence.Configurations;

internal sealed class IdentityLinkingSettingsConfiguration : IEntityTypeConfiguration<IdentityLinkingSettings>
{
    public void Configure(EntityTypeBuilder<IdentityLinkingSettings> builder)
    {
        builder.ToTable("identity_linking_settings");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.SmsSender).HasMaxLength(IdentityLinkingSettings.MaxNumericSenderLength);
        builder.Property(s => s.EmailSender).HasMaxLength(IdentityLinkingSettings.MaxEmailLength);
        builder.Property(s => s.MaxSmsPerHour).HasDefaultValue(200);
        builder.Property(s => s.AllowedCountryCodes).HasColumnType("text[]").HasDefaultValueSql("'{995}'");
        builder.Property(s => s.Revision).IsConcurrencyToken();
        builder.Ignore(s => s.CodeLifetime);
        builder.Ignore(s => s.ResendCooldown);
        builder.Ignore(s => s.AccessTokenLifetime);
        builder.Ignore(s => s.RefreshTokenLifetime);
        builder.Ignore(s => s.DomainEvents);
    }
}

internal sealed class OAuthClientConfiguration : IEntityTypeConfiguration<OAuthClient>
{
    public void Configure(EntityTypeBuilder<OAuthClient> builder)
    {
        builder.ToTable("oauth_clients");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).HasConversion(id => id.Value, value => new OAuthClientId(value));
        builder.Property(c => c.AgentId).HasConversion(id => id.Value, value => new AgentId(value));
        builder.Property(c => c.Name).HasMaxLength(OAuthClient.MaxNameLength);
        builder.Property(c => c.RedirectUris).HasColumnType("text[]");
        builder.Property(c => c.SecretHash).HasMaxLength(64);
        builder.Property(c => c.Confidential);
        builder.Property(c => c.CreatedAt);
        builder.Property(c => c.Revision).IsConcurrencyToken();
        builder.Ignore(c => c.IsActive);
        builder.Ignore(c => c.DomainEvents);
        builder.HasIndex(c => c.AgentId);
        builder.HasOne<Agent>().WithMany().HasForeignKey(c => c.AgentId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class AuthorizationRequestConfiguration : IEntityTypeConfiguration<AuthorizationRequest>
{
    public void Configure(EntityTypeBuilder<AuthorizationRequest> builder)
    {
        builder.ToTable("oauth_authorization_requests");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).HasConversion(id => id.Value, value => new AuthorizationRequestId(value));
        builder.Property(r => r.ClientId).HasConversion(id => id.Value, value => new OAuthClientId(value));
        builder.Property(r => r.AgentId).HasConversion(id => id.Value, value => new AgentId(value));
        builder.Property(r => r.LinkId).HasConversion(new ValueConverter<IdentityLinkId, Guid>(id => id.Value, value => new IdentityLinkId(value)));
        builder.Property(r => r.RedirectUri).HasMaxLength(OAuthClient.MaxRedirectUriLength);
        builder.Property(r => r.Scopes).HasColumnType("text[]");
        builder.Property(r => r.State).HasMaxLength(AuthorizationRequest.MaxStateLength);
        builder.Property(r => r.CodeChallenge).HasMaxLength(64);
        builder.Property(r => r.Locale).HasMaxLength(8);
        builder.Property(r => r.BrowserBindingHash).HasMaxLength(64);
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(32);
        builder.Property(r => r.PhoneHash).HasMaxLength(64);
        builder.Property(r => r.MaskedPhone).HasMaxLength(32);
        builder.Property(r => r.OtpHash).HasMaxLength(64);
        builder.Property(r => r.CustomerRef).HasMaxLength(256);
        builder.Property(r => r.MaskedEmail).HasMaxLength(IdentityLinkingSettings.MaxEmailLength);
        builder.Property(r => r.EmailCodeHash).HasMaxLength(64);
        builder.Property(r => r.CodeHash).HasMaxLength(64);
        builder.Property(r => r.CreatedAt);
        builder.Property(r => r.ExpiresAt);
        builder.Property(r => r.Revision).IsConcurrencyToken();
        builder.Ignore(r => r.DomainEvents);
        builder.HasIndex(r => r.CodeHash).IsUnique().HasFilter("code_hash is not null");
        builder.HasIndex(r => r.ExpiresAt);
        builder.HasOne<OAuthClient>().WithMany().HasForeignKey(r => r.ClientId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class IdentityLinkConfiguration : IEntityTypeConfiguration<IdentityLink>
{
    public void Configure(EntityTypeBuilder<IdentityLink> builder)
    {
        builder.ToTable("identity_links");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Id).HasConversion(id => id.Value, value => new IdentityLinkId(value));
        builder.Property(l => l.ClientId).HasConversion(id => id.Value, value => new OAuthClientId(value));
        builder.Property(l => l.AgentId).HasConversion(id => id.Value, value => new AgentId(value));
        builder.Property(l => l.CustomerRef).HasMaxLength(256);
        builder.Property(l => l.PhoneHash).HasMaxLength(64);
        builder.Property(l => l.MaskedPhone).HasMaxLength(32);
        builder.Property(l => l.Scopes).HasColumnType("text[]");
        builder.Property(l => l.Locale).HasMaxLength(8);
        builder.Property(l => l.RevokedReason).HasMaxLength(64);
        builder.Property(l => l.CreatedAt);
        builder.Property(l => l.Revision).IsConcurrencyToken();
        builder.Ignore(l => l.IsActive);
        builder.Ignore(l => l.DomainEvents);
        // One live link per customer and client: linking again refreshes it.
        builder.HasIndex(l => new { l.ClientId, l.CustomerRef }).IsUnique().HasFilter("revoked_at is null");
        builder.HasIndex(l => l.PhoneHash);
        builder.HasOne<OAuthClient>().WithMany().HasForeignKey(l => l.ClientId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class OAuthTokenConfiguration : IEntityTypeConfiguration<OAuthToken>
{
    public void Configure(EntityTypeBuilder<OAuthToken> builder)
    {
        builder.ToTable("oauth_tokens");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.LinkId).HasConversion(id => id.Value, value => new IdentityLinkId(value));
        builder.Property(t => t.ClientId).HasConversion(id => id.Value, value => new OAuthClientId(value));
        builder.Property(t => t.Kind).HasMaxLength(16);
        builder.Property(t => t.TokenHash).HasMaxLength(64);
        builder.Property(t => t.Scopes).HasColumnType("text[]");
        builder.HasIndex(t => t.TokenHash).IsUnique();
        builder.HasIndex(t => t.LinkId);
        builder.HasIndex(t => t.ExpiresAt);
        builder.HasOne<IdentityLink>().WithMany().HasForeignKey(t => t.LinkId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<OAuthClient>().WithMany().HasForeignKey(t => t.ClientId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class PhoneEventConfiguration : IEntityTypeConfiguration<PhoneEvent>
{
    public void Configure(EntityTypeBuilder<PhoneEvent> builder)
    {
        builder.ToTable("phone_events");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.PhoneHash).HasMaxLength(64);
        builder.Property(e => e.Kind).HasMaxLength(16);
        builder.HasIndex(e => new { e.PhoneHash, e.Kind, e.At });
    }
}
