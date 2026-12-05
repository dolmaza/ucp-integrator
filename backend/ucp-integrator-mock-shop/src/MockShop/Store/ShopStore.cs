using System.Globalization;
using System.Threading.Channels;
using UcpIntegrator.MockShop.Carts;
using UcpIntegrator.MockShop.Catalog;
using UcpIntegrator.MockShop.Customers;
using UcpIntegrator.MockShop.Orders;

namespace UcpIntegrator.MockShop.Store;

/// <summary>The whole shop in memory, behind one lock: simple, deterministic, and reset on restart.</summary>
internal sealed class ShopStore(TimeProvider clock)
{
    private readonly Lock _gate = new();
    private readonly Dictionary<int, Product> _products = CatalogSeed.Products().ToDictionary(p => p.Id);
    private readonly Dictionary<int, Customer> _customers = CustomerSeed.Customers().ToDictionary(c => c.Id);
    private readonly Dictionary<string, Cart> _carts = new(StringComparer.Ordinal);
    private readonly Dictionary<int, Order> _orders = [];
    private readonly List<OrderChange> _changes = [];
    private int _nextOrderId = 1001;

    /// <summary>Every order status change, for the webhook dispatcher.</summary>
    public Channel<OrderChange> Changes { get; } = Channel.CreateUnbounded<OrderChange>();

    public IReadOnlyDictionary<int, Product> Products => _products;

    public (IReadOnlyList<Product> Items, int Total) Search(string? query, string? category, int page, int perPage)
    {
        lock (_gate)
        {
            var matches = _products.Values
                .Where(p => string.IsNullOrWhiteSpace(query)
                    || p.Sku.Contains(query, StringComparison.OrdinalIgnoreCase)
                    || p.Names.Values.Any(n => n.Contains(query, StringComparison.OrdinalIgnoreCase)))
                .Where(p => string.IsNullOrWhiteSpace(category) || string.Equals(p.Category, category, StringComparison.OrdinalIgnoreCase))
                .OrderBy(p => p.Id)
                .ToList();
            return ([.. matches.Skip((page - 1) * perPage).Take(perPage)], matches.Count);
        }
    }

    /// <summary>Reprices a product, as a merchant would mid-checkout; carts are priced on read, so they follow.</summary>
    public ShopResult<Product> SetPrice(int id, decimal price)
    {
        lock (_gate)
        {
            if (!_products.TryGetValue(id, out var product))
            {
                return ShopError.NotFound("Product");
            }

            product.Price = price;
            return product;
        }
    }

    public IReadOnlyList<Product> FindProducts(IEnumerable<int> ids)
    {
        lock (_gate)
        {
            return [.. ids.Distinct().Where(_products.ContainsKey).Select(id => _products[id])];
        }
    }

    public Cart CreateCart(string currency)
    {
        lock (_gate)
        {
            var cart = new Cart { Token = $"c_{Guid.NewGuid():N}", Currency = currency };
            _carts[cart.Token] = cart;
            return cart;
        }
    }

    public ShopResult<Cart> GetCart(string token)
    {
        lock (_gate)
        {
            return _carts.TryGetValue(token, out var cart) ? cart : ShopError.NotFound("Cart");
        }
    }

    public ShopResult<Cart> SetItems(string token, IReadOnlyList<(int ProductId, int Quantity)> items) => UpdateCart(token, cart =>
    {
        foreach (var (productId, quantity) in items)
        {
            if (!_products.TryGetValue(productId, out var product))
            {
                return ShopError.NotFound($"Product {productId}");
            }

            if (quantity < 1)
            {
                return new ShopError(StatusCodes.Status422UnprocessableEntity, "invalid_quantity", "Quantities start at 1.");
            }

            if (quantity > product.Stock)
            {
                return new ShopError(StatusCodes.Status409Conflict, "insufficient_stock", $"Only {product.Stock} of {product.Sku} left.");
            }
        }

        cart.Items.Clear();
        cart.Items.AddRange(items.Select((item, index) =>
            new CartItem((index + 1).ToString(CultureInfo.InvariantCulture), item.ProductId, item.Quantity)));
        return null;
    });

    public ShopResult<Cart> SetCustomer(string token, CartCustomer customer) => UpdateCart(token, cart =>
    {
        cart.Customer = customer;
        return null;
    });

    public ShopResult<Cart> SetShippingAddress(string token, Address address) => UpdateCart(token, cart =>
    {
        cart.ShippingAddress = address;
        if (cart.ShippingMethodId is { } chosen && Pricing.MethodsFor(cart).All(m => m.Id != chosen))
        {
            cart.ShippingMethodId = null;
        }

        return null;
    });

    public ShopResult<Cart> SetShippingMethod(string token, string methodId) => UpdateCart(token, cart =>
    {
        if (Pricing.MethodsFor(cart).All(m => m.Id != methodId))
        {
            return new ShopError(StatusCodes.Status422UnprocessableEntity, "invalid_shipping_method", $"'{methodId}' is not available for this cart.");
        }

        cart.ShippingMethodId = methodId;
        return null;
    });

    public ShopResult<Cart> SetCoupons(string token, IReadOnlyList<string> codes) => UpdateCart(token, cart =>
    {
        if (codes.FirstOrDefault(c => !Pricing.CouponRates.ContainsKey(c)) is { } unknown)
        {
            return new ShopError(StatusCodes.Status422UnprocessableEntity, "invalid_coupon", $"Coupon '{unknown}' does not exist or has expired.");
        }

        cart.Coupons.Clear();
        cart.Coupons.AddRange(codes.Select(c => c.ToUpperInvariant()).Distinct());
        return null;
    });

    public ShopResult<Order> PlaceOrder(string cartToken)
    {
        lock (_gate)
        {
            if (!_carts.TryGetValue(cartToken, out var cart))
            {
                return ShopError.NotFound("Cart");
            }

            if (Unplaceable(cart) is { } problem)
            {
                return problem;
            }

            foreach (var item in cart.Items)
            {
                _products[item.ProductId].Stock -= item.Quantity;
            }

            var order = new Order
            {
                Id = _nextOrderId++,
                Currency = cart.Currency,
                Items = [.. cart.Items],
                Totals = Pricing.Totals(cart, _products),
                CustomerId = _customers.Values.FirstOrDefault(c => c.Phone == cart.Customer?.Phone)?.Id,
                CreatedAt = clock.GetUtcNow(),
            };
            _orders[order.Id] = order;
            _carts.Remove(cartToken);
            Record(order);
            return order;
        }
    }

    public ShopResult<Order> GetOrder(int id)
    {
        lock (_gate)
        {
            return _orders.TryGetValue(id, out var order) ? order : ShopError.NotFound("Order");
        }
    }

    public (IReadOnlyList<Order> Items, int Total) OrdersOf(int customerId, int page, int perPage)
    {
        lock (_gate)
        {
            var orders = _orders.Values.Where(o => o.CustomerId == customerId).OrderByDescending(o => o.Id).ToList();
            return ([.. orders.Skip((page - 1) * perPage).Take(perPage)], orders.Count);
        }
    }

    public ShopResult<Order> Cancel(int id) => UpdateOrder<Order>(id, order =>
    {
        if (order.Status is "completed" or "cancelled" or "shipped")
        {
            return new ShopError(StatusCodes.Status409Conflict, "not_cancellable", $"A {order.Status} order can't be cancelled.");
        }

        foreach (var item in order.Items)
        {
            _products[item.ProductId].Stock += item.Quantity;
        }

        return Transition(order, "cancelled");
    });

    public ShopResult<Order> Ship(int id, string carrier, string? trackingNumber) => UpdateOrder<Order>(id, order =>
    {
        if (order.Status is not ("processing" or "on-hold" or "shipped"))
        {
            return new ShopError(StatusCodes.Status409Conflict, "not_shippable", $"A {order.Status} order can't be shipped.");
        }

        var number = trackingNumber ?? $"TRK{order.Id:D8}";
        order.Shipment = new Shipment(carrier, number, $"https://tracking.example/{Uri.EscapeDataString(number)}");
        return Transition(order, "shipped");
    });

    public ShopResult<Order> Complete(int id) => UpdateOrder<Order>(id, order =>
        order.Status is "processing" or "on-hold" or "shipped"
            ? Transition(order, "completed")
            : new ShopError(StatusCodes.Status409Conflict, "not_completable", $"A {order.Status} order can't be completed."));

    /// <summary>Paying an order that is already paid answers success again, as gateways do for retried requests.</summary>
    public ShopResult<PaymentAttempt> Pay(int id, string method, string? token) => UpdateOrder<PaymentAttempt>(id, order =>
    {
        if (order.Status is "processing" or "completed")
        {
            return new PaymentAttempt("success", order, order.TransactionId, null);
        }

        if (order.Status != "pending")
        {
            return new ShopError(StatusCodes.Status409Conflict, "not_payable", $"A {order.Status} order can't be paid.");
        }

        switch (method)
        {
            case "cod":
                order.PaymentMethod = method;
                Transition(order, "on-hold");
                return new PaymentAttempt("success", order, null, null);
            case "card":
                order.PaymentMethod = method;
                return new PaymentAttempt("redirect", order, null, null);
            case "wallet" when token is "tok_declined":
                return new PaymentAttempt("failure", order, null, "The card was declined.");
            case "wallet" when token is { Length: > 0 }:
                order.PaymentMethod = method;
                order.TransactionId = NewTransactionId();
                Transition(order, "processing");
                return new PaymentAttempt("success", order, order.TransactionId, null);
            default:
                return new ShopError(StatusCodes.Status422UnprocessableEntity, "invalid_payment_method", $"'{method}' with that token is not a payment method of this shop.");
        }
    });

    public ShopResult<PaymentAttempt> PayWithSavedCard(int id, string cardId) => UpdateOrder<PaymentAttempt>(id, order =>
    {
        var card = order.CustomerId is { } customerId ? _customers[customerId].Cards.FirstOrDefault(c => c.Id == cardId) : null;
        if (card is null)
        {
            return new ShopError(StatusCodes.Status422UnprocessableEntity, "invalid_token", "That saved card does not belong to the order's customer.");
        }

        if (order.Status is "pending" or "on-hold")
        {
            order.PaymentMethod = "saved_card";
            order.TransactionId = NewTransactionId();
            Transition(order, "processing");
        }
        else if (order.Status is not ("processing" or "completed"))
        {
            return new ShopError(StatusCodes.Status409Conflict, "not_payable", $"A {order.Status} order can't be paid.");
        }

        return new PaymentAttempt("success", order, order.TransactionId, null);
    });

    /// <summary>
    /// The buyer's choice on the payment page: <c>approve</c> pays, <c>later</c> leaves the order on hold for a bank
    /// transfer (WooCommerce BACS), anything else declines.
    /// </summary>
    public ShopResult<Order> CompleteHostedPayment(int id, string outcome) => UpdateOrder<Order>(id, order =>
    {
        if (order.Status != "pending")
        {
            return order;
        }

        switch (outcome)
        {
            case "approve":
                order.TransactionId = NewTransactionId();
                return Transition(order, "processing");
            case "later":
                order.PaymentMethod = "bacs";
                return Transition(order, "on-hold");
            default:
                return Transition(order, "failed");
        }
    });

    public IReadOnlyList<Customer> CustomersByPhone(string phone)
    {
        lock (_gate)
        {
            return [.. _customers.Values.Where(c => c.Phone == phone)];
        }
    }

    public ShopResult<Customer> GetCustomer(int id)
    {
        lock (_gate)
        {
            return _customers.TryGetValue(id, out var customer) ? customer : ShopError.NotFound("Customer");
        }
    }

    public IReadOnlyList<OrderChange> ChangesSince(long since, int limit)
    {
        lock (_gate)
        {
            return [.. _changes.Where(c => c.Sequence > since).Take(limit)];
        }
    }

    private static string NewTransactionId() => $"tx_{Guid.NewGuid():N}"[..14];

    private ShopError? Unplaceable(Cart cart)
    {
        if (cart.Items.Count == 0)
        {
            return new(StatusCodes.Status422UnprocessableEntity, "empty_cart", "The cart is empty.");
        }

        if (cart.ShippingAddress is null)
        {
            return new(StatusCodes.Status422UnprocessableEntity, "missing_address", "The cart has no shipping address.");
        }

        if (cart.ShippingMethodId is null)
        {
            return new(StatusCodes.Status422UnprocessableEntity, "missing_shipping_method", "Choose a shipping method first.");
        }

        return cart.Items.FirstOrDefault(i => _products[i.ProductId].Stock < i.Quantity) is { } lacking
            ? new(StatusCodes.Status409Conflict, "out_of_stock", $"{_products[lacking.ProductId].Sku} is out of stock.")
            : null;
    }

    private ShopResult<Cart> UpdateCart(string token, Func<Cart, ShopError?> change)
    {
        lock (_gate)
        {
            if (!_carts.TryGetValue(token, out var cart))
            {
                return ShopError.NotFound("Cart");
            }

            return change(cart) is { } error ? error : cart;
        }
    }

    private ShopResult<T> UpdateOrder<T>(int id, Func<Order, ShopResult<T>> change)
    {
        lock (_gate)
        {
            return _orders.TryGetValue(id, out var order) ? change(order) : ShopError.NotFound("Order");
        }
    }

    private Order Transition(Order order, string status)
    {
        order.Status = status;
        Record(order);
        return order;
    }

    private void Record(Order order)
    {
        var change = new OrderChange(_changes.Count + 1, order.Id, order.Status, clock.GetUtcNow());
        _changes.Add(change);
        Changes.Writer.TryWrite(change);
    }
}
