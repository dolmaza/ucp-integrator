using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Abstractions.Caching;
using UcpIntegrator.Application.Abstractions.Commerce;
using UcpIntegrator.Application.Abstractions.Commerce.Inputs;
using UcpIntegrator.Application.Abstractions.Commerce.Models;
using UcpIntegrator.Application.Ucp;
using UcpIntegrator.Application.Ucp.Shopping;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Catalog;

/// <summary>
/// Catalog reads through a short-TTL cache-aside (PLAN §3.4). Keys carry the connector version, so publishing a
/// new connector version never serves products mapped by the old one.
/// </summary>
internal sealed class CatalogReader(ICacheStore cache, IOptions<UcpOptions> options, ILogger<CatalogReader> logger)
{
    public async Task<Result<CatalogPage>> SearchAsync(CommercePorts ports, CatalogSearchInput input, CancellationToken cancellationToken)
    {
        var key = Key(ports, "search", input);
        if (await cache.GetAsync<CatalogPage>(key, cancellationToken) is { } cached)
        {
            return cached;
        }

        var page = await ports.Catalog.SearchAsync(input, cancellationToken);
        if (page.IsFailure)
        {
            return PlatformFailures.Unavailable(logger, "catalog.search", page.Error);
        }

        await cache.SetAsync(key, page.Value, options.Value.CatalogCacheTtl, cancellationToken);
        return page;
    }

    public async Task<Result<IReadOnlyList<CanonicalProduct>>> LookupAsync(
        CommercePorts ports, IReadOnlyList<string> productIds, string? locale, CancellationToken cancellationToken)
    {
        if (productIds.Count == 0)
        {
            return Result.Success<IReadOnlyList<CanonicalProduct>>([]);
        }

        var input = new CatalogLookupInput([.. productIds.Order(StringComparer.Ordinal)], locale);
        var key = Key(ports, "lookup", input);
        if (await cache.GetAsync<CatalogLookupResult>(key, cancellationToken) is { } cached)
        {
            return Result.Success(cached.Items);
        }

        var found = await ports.Catalog.LookupAsync(input, cancellationToken);
        if (found.IsFailure)
        {
            return PlatformFailures.IsRefusal(found.Error)
                ? Result.Success<IReadOnlyList<CanonicalProduct>>([])
                : PlatformFailures.Unavailable(logger, "catalog.lookup", found.Error);
        }

        await cache.SetAsync(key, found.Value, options.Value.CatalogCacheTtl, cancellationToken);
        return Result.Success(found.Value.Items);
    }

    private static string Key<T>(CommercePorts ports, string operation, T input)
    {
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(input))));
        return $"ucp:catalog:v{ports.VersionNumber}:{operation}:{hash}";
    }
}
