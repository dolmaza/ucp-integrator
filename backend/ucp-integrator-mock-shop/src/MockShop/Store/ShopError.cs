namespace UcpIntegrator.MockShop.Store;

/// <summary>An error the way this shop reports it: an HTTP status and a body of <c>{ code, message }</c>.</summary>
internal sealed record ShopError(int Status, string Code, string Message)
{
    public static ShopError NotFound(string what) => new(StatusCodes.Status404NotFound, "not_found", $"{what} not found.");

    public IResult ToResult() => TypedResults.Json(new { code = Code, message = Message }, statusCode: Status);
}
