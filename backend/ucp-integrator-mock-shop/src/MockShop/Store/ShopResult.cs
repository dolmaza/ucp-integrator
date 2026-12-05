namespace UcpIntegrator.MockShop.Store;

internal readonly record struct ShopResult<T>(T? Value, ShopError? Error)
{
    public static implicit operator ShopResult<T>(T value) => new(value, null);

    public static implicit operator ShopResult<T>(ShopError error) => new(default, error);

    public IResult ToResult(Func<T, object> view) => Error is { } error ? error.ToResult() : TypedResults.Ok(view(Value!));
}
