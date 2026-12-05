using System.Security.Cryptography;
using System.Text.Json;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Ucp;
using UcpIntegrator.Application.Ucp.Models.Profile;
using UcpIntegrator.Application.Ucp.Profile;

namespace UcpIntegrator.Api.Endpoints.Ucp;

/// <summary>The business profile agents discover this store by (overview, Discovery).</summary>
internal sealed class WellKnownEndpoints : IEndpointGroup
{
    public const string Path = "/.well-known/ucp";

    public void Map(IEndpointRouteBuilder app) =>
        app.MapGet(Path, async (HttpContext context, IQueryHandler<GetBusinessProfileQuery, BusinessProfileDocument> handler) =>
            {
                var origin = $"{context.Request.Scheme}://{context.Request.Host}";
                var profile = await handler.HandleAsync(new GetBusinessProfileQuery(origin), context.RequestAborted);
                var body = JsonSerializer.SerializeToUtf8Bytes(profile.Value, UcpJson.Options);
                var etag = $"\"{Convert.ToHexStringLower(SHA256.HashData(body))[..32]}\"";

                context.Response.Headers.CacheControl = "public, max-age=300";
                context.Response.Headers.ETag = etag;
                return context.Request.Headers.IfNoneMatch.Contains(etag)
                    ? Results.StatusCode(StatusCodes.Status304NotModified)
                    : TypedResults.Bytes(body, "application/json");
            })
            .AllowAnonymous()
            .ExcludeFromDescription();
}
