using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace UcpIntegrator.MockShop;

internal sealed class ApiKeyFilter(IOptions<ShopOptions> options) : IEndpointFilter
{
    public const string HeaderName = "X-Api-Key";

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var presented = Encoding.UTF8.GetBytes(context.HttpContext.Request.Headers[HeaderName].ToString());
        return CryptographicOperations.FixedTimeEquals(presented, Encoding.UTF8.GetBytes(options.Value.ApiKey))
            ? await next(context)
            : TypedResults.Json(new { code = "unauthorized", message = "Missing or wrong API key." }, statusCode: StatusCodes.Status401Unauthorized);
    }
}
