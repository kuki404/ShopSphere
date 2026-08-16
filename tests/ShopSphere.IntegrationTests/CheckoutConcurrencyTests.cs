using System.Net;
using System.Net.Http.Json;
using ShopSphere.Application.Dtos;

namespace ShopSphere.IntegrationTests;

[Collection("Integration")]
public class CheckoutConcurrencyTests(ShopSphereWebApplicationFactory factory)
{
    private static readonly CheckoutRequest Shipping = new("Jane Doe", "1 Main St", "Springfield", "62704", "USA");

    [Fact]
    public async Task Checkout_WithSufficientStock_DecrementsStockAndSnapshotsPrice()
    {
        var productId = await factory.SeedProductAsync(stock: 5, price: 12.50m);
        var (client, _, _) = await factory.RegisterAndAuthenticateAsync();

        var addToCart = await client.PostAsJsonAsync("/api/cart/items", new AddCartItemRequest(productId, 2));
        addToCart.EnsureSuccessStatusCode();

        var checkout = await client.PostAsJsonAsync("/api/orders/checkout", Shipping);
        Assert.Equal(HttpStatusCode.OK, checkout.StatusCode);

        var order = await checkout.Content.ReadFromJsonAsync<OrderDto>();
        Assert.NotNull(order);
        Assert.Equal(25.00m, order!.TotalAmount);

        var product = await client.GetFromJsonAsync<ProductDto>($"/api/products/{productId}");
        Assert.Equal(3, product!.StockQuantity); // 5 - 2

        // The cart is cleared after a successful checkout.
        var cart = await client.GetFromJsonAsync<CartDto>("/api/cart");
        Assert.Empty(cart!.Items);
    }

    [Fact]
    public async Task Checkout_ExceedingLiveStock_ReturnsConflictAndLeavesStockUnchanged()
    {
        var productId = await factory.SeedProductAsync(stock: 1);
        var (client, _, _) = await factory.RegisterAndAuthenticateAsync();

        await client.PostAsJsonAsync("/api/cart/items", new AddCartItemRequest(productId, 5));

        var checkout = await client.PostAsJsonAsync("/api/orders/checkout", Shipping);
        Assert.Equal(HttpStatusCode.Conflict, checkout.StatusCode);

        var product = await client.GetFromJsonAsync<ProductDto>($"/api/products/{productId}");
        Assert.Equal(1, product!.StockQuantity); // untouched — the failed checkout never decremented anything
    }

    /// <summary>
    /// The core race-condition proof required by spec: two customers simultaneously try to buy
    /// the LAST unit of the same product. Exactly one checkout must succeed; the other must get a
    /// clear conflict, and StockQuantity must never go negative — that's what
    /// Product.RowVersion + OrderService.CheckoutAsync's DbUpdateConcurrencyException handling is for.
    /// </summary>
    [Fact]
    public async Task Checkout_TwoConcurrentBuyersOfTheLastUnit_ExactlyOneSucceeds()
    {
        var productId = await factory.SeedProductAsync(stock: 1);

        var (clientA, _, _) = await factory.RegisterAndAuthenticateAsync();
        var (clientB, _, _) = await factory.RegisterAndAuthenticateAsync();

        await clientA.PostAsJsonAsync("/api/cart/items", new AddCartItemRequest(productId, 1));
        await clientB.PostAsJsonAsync("/api/cart/items", new AddCartItemRequest(productId, 1));

        var checkoutA = clientA.PostAsJsonAsync("/api/orders/checkout", Shipping);
        var checkoutB = clientB.PostAsJsonAsync("/api/orders/checkout", Shipping);
        var results = await Task.WhenAll(checkoutA, checkoutB);

        var successCount = results.Count(r => r.StatusCode == HttpStatusCode.OK);
        var conflictCount = results.Count(r => r.StatusCode == HttpStatusCode.Conflict);

        Assert.Equal(1, successCount);
        Assert.Equal(1, conflictCount);

        var finalStock = await clientA.GetFromJsonAsync<ProductDto>($"/api/products/{productId}");
        Assert.Equal(0, finalStock!.StockQuantity); // never negative
    }
}
