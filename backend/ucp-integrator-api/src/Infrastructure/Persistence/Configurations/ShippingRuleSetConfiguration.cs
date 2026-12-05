using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using UcpIntegrator.Domain.Shipping;

namespace UcpIntegrator.Infrastructure.Persistence.Configurations;

internal sealed class ShippingRuleSetConfiguration : IEntityTypeConfiguration<ShippingRuleSet>
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public void Configure(EntityTypeBuilder<ShippingRuleSet> builder)
    {
        builder.ToTable("shipping_rule_sets");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Currency).HasMaxLength(3);
        builder.Property(r => r.Revision).IsConcurrencyToken();
        builder.Ignore(r => r.DomainEvents);

        // The rates are replaced as a whole, so they live in one document rather than a child table.
        builder.Property(r => r.Rates)
            .HasColumnType("jsonb")
            .HasConversion(
                rates => JsonSerializer.Serialize(rates, Json),
                json => JsonSerializer.Deserialize<List<ShippingRate>>(json, Json) ?? new List<ShippingRate>(),
                new ValueComparer<IReadOnlyList<ShippingRate>>(
                    (a, b) => JsonSerializer.Serialize(a, Json) == JsonSerializer.Serialize(b, Json),
                    rates => JsonSerializer.Serialize(rates, Json).GetHashCode(StringComparison.Ordinal),
                    rates => rates.ToList()));
    }
}
