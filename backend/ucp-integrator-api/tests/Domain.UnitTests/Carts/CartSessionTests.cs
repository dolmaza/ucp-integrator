using UcpIntegrator.Domain.Carts;

namespace UcpIntegrator.Domain.UnitTests.Carts;

public sealed class CartSessionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Use_ExtendsTheExpiry()
    {
        var cart = CartSession.Start("cart-1", "GEL", "https://agent.example/profile", Now, TimeSpan.FromDays(1));

        cart.Use(Now.AddHours(20), TimeSpan.FromDays(1)).IsSuccess.Should().BeTrue();

        cart.ExpiresAt.Should().Be(Now.AddHours(44));
        cart.Id.Value.Should().StartWith("cart_");
    }

    [Fact]
    public void CanceledOrExpiredCart_IsNoLongerAvailable()
    {
        var expired = CartSession.Start("cart-1", "GEL", "https://agent.example/profile", Now, TimeSpan.FromDays(1));
        var canceled = CartSession.Start("cart-2", "GEL", "https://agent.example/profile", Now, TimeSpan.FromDays(1));

        canceled.Cancel(Now).IsSuccess.Should().BeTrue();

        expired.IsAvailable(Now.AddDays(1)).Should().BeFalse();
        expired.Use(Now.AddDays(2), TimeSpan.FromDays(1)).Error.Should().Be(CartErrors.NotFound);
        canceled.IsAvailable(Now).Should().BeFalse();
        canceled.Cancel(Now).Error.Should().Be(CartErrors.NotFound);
    }
}
