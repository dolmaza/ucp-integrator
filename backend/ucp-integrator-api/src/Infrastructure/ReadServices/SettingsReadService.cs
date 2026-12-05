using System.Text.Json;
using Dapper;
using Npgsql;
using UcpIntegrator.Application.Abstractions.Settings;
using UcpIntegrator.Application.Shipping.Dtos;
using UcpIntegrator.Application.Store.Dtos;
using UcpIntegrator.Domain.Shipping;
using UcpIntegrator.Domain.Store;
using UcpIntegrator.Infrastructure.Persistence.Configurations;

namespace UcpIntegrator.Infrastructure.ReadServices;

internal sealed class SettingsReadService(NpgsqlDataSource dataSource) : ISettingsReadService
{
    public async Task<StoreSettingsDto?> GetStoreSettingsAsync(CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var row = await connection.QuerySingleOrDefaultAsync<StoreRecord>(new CommandDefinition(
            """
            select revision, name, currency, storefront_url, terms_url, privacy_url,
                   require_contact, require_full_name, require_personal_id, require_district, require_landmark
            from store_settings order by id limit 1
            """,
            cancellationToken: cancellationToken));
        return row is null
            ? null
            : new StoreSettingsDto(
                row.Revision, row.Name, row.Currency, row.StorefrontUrl, row.TermsUrl, row.PrivacyUrl,
                new BuyerFieldsDto(
                    Enum.Parse<ContactRequirement>(row.RequireContact), row.RequireFullName, row.RequirePersonalId, row.RequireDistrict,
                    row.RequireLandmark));
    }

    public async Task<ShippingRulesDto?> GetShippingRulesAsync(CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var row = await connection.QuerySingleOrDefaultAsync<RulesRecord>(new CommandDefinition(
            "select revision, currency, rates::text as rates from shipping_rule_sets order by id limit 1",
            cancellationToken: cancellationToken));
        if (row is null)
        {
            return null;
        }

        var rates = JsonSerializer.Deserialize<List<ShippingRate>>(row.Rates, ShippingRuleSetConfiguration.Json) ?? [];
        return new ShippingRulesDto(row.Revision, row.Currency, [.. rates.Select(ShippingRateDto.From)]);
    }

    private sealed class StoreRecord
    {
        public int Revision { get; init; }

        public required string Name { get; init; }

        public required string Currency { get; init; }

        public string? StorefrontUrl { get; init; }

        public string? TermsUrl { get; init; }

        public string? PrivacyUrl { get; init; }

        public required string RequireContact { get; init; }

        public bool RequireFullName { get; init; }

        public bool RequirePersonalId { get; init; }

        public bool RequireDistrict { get; init; }

        public bool RequireLandmark { get; init; }
    }

    private sealed class RulesRecord
    {
        public int Revision { get; init; }

        public required string Currency { get; init; }

        public required string Rates { get; init; }
    }
}
