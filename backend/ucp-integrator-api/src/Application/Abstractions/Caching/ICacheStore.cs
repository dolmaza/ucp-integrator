namespace UcpIntegrator.Application.Abstractions.Caching;

/// <summary>Distributed cache-aside. A cache outage reads as a miss: callers fall back to the source.</summary>
public interface ICacheStore
{
    Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken)
        where T : class;

    Task SetAsync<T>(string key, T value, TimeSpan timeToLive, CancellationToken cancellationToken)
        where T : class;
}
