using System.Net;
using System.Net.Http.Json;
using Shouldly;
using ShopSphere.Application.Dtos;
using ShopSphere.Domain.Enums;

namespace ShopSphere.IntegrationTests;

[Collection("Integration")]
public class OrderFulfilmentTests(ShopSphereWebApplicationFactory factory)
{
    private static readonly CheckoutRequest Shipping = new("Jane Doe", "1 Main St", "Springfield", "62704", "USA");

    private async Task<Guid> PlaceOrderAsync(CancellationToken ct)
    {
        var productId = await factory.SeedProductAsync(ct, stock: 10);
        var (client, _, _) = await factory.RegisterAndAuthenticateAsync(ct);
        await client.PostAsJsonAsync("/api/cart/items", new AddCartItemRequest(productId, 1), ct);
        var checkout = await client.PostAsJsonAsync("/api/orders/checkout", Shipping, ct);
        var order = await checkout.Content.ReadFromJsonAsync<OrderDto>(ct);
        return order!.Id;
    }

    [Fact]
    public async Task Ship_AsAdmin_OnPaidOrder_MarksShipped()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var orderId = await PlaceOrderAsync(ct);
        var (admin, _) = await factory.RegisterAndAuthenticateAsAdminAsync(ct);

        var response = await admin.PostAsync($"/api/orders/{orderId}/ship", content: null, ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var summary = await response.Content.ReadFromJsonAsync<OrderSummaryDto>(ct);
        summary!.Status.ShouldBe(OrderStatus.Shipped);
    }

    [Fact]
    public async Task Ship_AsCustomer_IsForbidden()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var orderId = await PlaceOrderAsync(ct);
        var (client, _, _) = await factory.RegisterAndAuthenticateAsync(ct);

        var response = await client.PostAsync($"/api/orders/{orderId}/ship", content: null, ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Cancel_AsAdmin_OnPaidOrder_MarksCancelled()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var orderId = await PlaceOrderAsync(ct);
        var (admin, _) = await factory.RegisterAndAuthenticateAsAdminAsync(ct);

        var response = await admin.PostAsync($"/api/orders/{orderId}/cancel", content: null, ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var summary = await response.Content.ReadFromJsonAsync<OrderSummaryDto>(ct);
        summary!.Status.ShouldBe(OrderStatus.Cancelled);
    }

    [Fact]
    public async Task Cancel_AfterShipped_ReturnsBadRequest()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var orderId = await PlaceOrderAsync(ct);
        var (admin, _) = await factory.RegisterAndAuthenticateAsAdminAsync(ct);

        var ship = await admin.PostAsync($"/api/orders/{orderId}/ship", content: null, ct);
        ship.StatusCode.ShouldBe(HttpStatusCode.OK);

        var cancel = await admin.PostAsync($"/api/orders/{orderId}/cancel", content: null, ct);

        cancel.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Ship_UnknownOrder_ReturnsNotFound()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var (admin, _) = await factory.RegisterAndAuthenticateAsAdminAsync(ct);

        var response = await admin.PostAsync($"/api/orders/{Guid.NewGuid()}/ship", content: null, ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
}
