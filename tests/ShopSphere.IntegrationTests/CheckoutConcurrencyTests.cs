using System.Net;
using System.Net.Http.Json;
using Shouldly;
using ShopSphere.Application.Dtos;

namespace ShopSphere.IntegrationTests;

[Collection("Integration")]
public class CheckoutConcurrencyTests(ShopSphereWebApplicationFactory factory)
{
    private static readonly CheckoutRequest Shipping = new("Jane Doe", "1 Main St", "Springfield", "62704", "USA");

    [Fact]
    public async Task Checkout_WithSufficientStock_DecrementsStockAndSnapshotsPrice()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var productId = await factory.SeedProductAsync(ct, stock: 5, price: 12.50m);
        var (client, _, _) = await factory.RegisterAndAuthenticateAsync(ct);

        var addToCart = await client.PostAsJsonAsync("/api/cart/items", new AddCartItemRequest(productId, 2), ct);
        addToCart.EnsureSuccessStatusCode();

        var checkout = await client.PostAsJsonAsync("/api/orders/checkout", Shipping, ct);
        checkout.StatusCode.ShouldBe(HttpStatusCode.OK);

        var order = await checkout.Content.ReadFromJsonAsync<OrderDto>(ct);
        order.ShouldNotBeNull();
        order!.TotalAmount.ShouldBe(25.00m);

        var product = await client.GetFromJsonAsync<ProductDto>($"/api/products/{productId}", ct);
        product!.StockQuantity.ShouldBe(3); // 5 - 2

        // The cart is cleared after a successful checkout.
        var cart = await client.GetFromJsonAsync<CartDto>("/api/cart", ct);
        cart!.Items.ShouldBeEmpty();
    }

    [Fact]
    public async Task Checkout_ExceedingLiveStock_ReturnsConflictAndLeavesStockUnchanged()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var productId = await factory.SeedProductAsync(ct, stock: 1);
        var (client, _, _) = await factory.RegisterAndAuthenticateAsync(ct);

        await client.PostAsJsonAsync("/api/cart/items", new AddCartItemRequest(productId, 5), ct);

        var checkout = await client.PostAsJsonAsync("/api/orders/checkout", Shipping, ct);
        checkout.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        var product = await client.GetFromJsonAsync<ProductDto>($"/api/products/{productId}", ct);
        product!.StockQuantity.ShouldBe(1); // untouched — the failed checkout never decremented anything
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
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var productId = await factory.SeedProductAsync(ct, stock: 1);

        var (clientA, _, _) = await factory.RegisterAndAuthenticateAsync(ct);
        var (clientB, _, _) = await factory.RegisterAndAuthenticateAsync(ct);

        await clientA.PostAsJsonAsync("/api/cart/items", new AddCartItemRequest(productId, 1), ct);
        await clientB.PostAsJsonAsync("/api/cart/items", new AddCartItemRequest(productId, 1), ct);

        var checkoutA = clientA.PostAsJsonAsync("/api/orders/checkout", Shipping, ct);
        var checkoutB = clientB.PostAsJsonAsync("/api/orders/checkout", Shipping, ct);
        var results = await Task.WhenAll(checkoutA, checkoutB);

        var successCount = results.Count(r => r.StatusCode == HttpStatusCode.OK);
        var conflictCount = results.Count(r => r.StatusCode == HttpStatusCode.Conflict);

        successCount.ShouldBe(1);
        conflictCount.ShouldBe(1);

        var finalStock = await clientA.GetFromJsonAsync<ProductDto>($"/api/products/{productId}", ct);
        finalStock!.StockQuantity.ShouldBe(0); // never negative
    }
}
