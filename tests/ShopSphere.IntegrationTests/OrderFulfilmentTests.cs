using System.Net;
using System.Net.Http.Json;
using ShopSphere.Application.Dtos;
using ShopSphere.Domain.Enums;

namespace ShopSphere.IntegrationTests;

[Collection("Integration")]
public class OrderFulfilmentTests(ShopSphereWebApplicationFactory factory)
{
    private static readonly CheckoutRequest Shipping = new("Jane Doe", "1 Main St", "Springfield", "62704", "USA");

    private async Task<Guid> PlaceOrderAsync()
    {
        var productId = await factory.SeedProductAsync(stock: 10);
        var (client, _, _) = await factory.RegisterAndAuthenticateAsync();
        await client.PostAsJsonAsync("/api/cart/items", new AddCartItemRequest(productId, 1));
        var checkout = await client.PostAsJsonAsync("/api/orders/checkout", Shipping);
        var order = await checkout.Content.ReadFromJsonAsync<OrderDto>();
        return order!.Id;
    }

    [Fact]
    public async Task Ship_AsAdmin_OnPaidOrder_MarksShipped()
    {
        var orderId = await PlaceOrderAsync();
        var (admin, _) = await factory.RegisterAndAuthenticateAsAdminAsync();

        var response = await admin.PostAsync($"/api/orders/{orderId}/ship", content: null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var summary = await response.Content.ReadFromJsonAsync<OrderSummaryDto>();
        Assert.Equal(OrderStatus.Shipped, summary!.Status);
    }

    [Fact]
    public async Task Ship_AsCustomer_IsForbidden()
    {
        var orderId = await PlaceOrderAsync();
        var (client, _, _) = await factory.RegisterAndAuthenticateAsync();

        var response = await client.PostAsync($"/api/orders/{orderId}/ship", content: null);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Cancel_AsAdmin_OnPaidOrder_MarksCancelled()
    {
        var orderId = await PlaceOrderAsync();
        var (admin, _) = await factory.RegisterAndAuthenticateAsAdminAsync();

        var response = await admin.PostAsync($"/api/orders/{orderId}/cancel", content: null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var summary = await response.Content.ReadFromJsonAsync<OrderSummaryDto>();
        Assert.Equal(OrderStatus.Cancelled, summary!.Status);
    }

    [Fact]
    public async Task Cancel_AfterShipped_ReturnsBadRequest()
    {
        var orderId = await PlaceOrderAsync();
        var (admin, _) = await factory.RegisterAndAuthenticateAsAdminAsync();

        var ship = await admin.PostAsync($"/api/orders/{orderId}/ship", content: null);
        Assert.Equal(HttpStatusCode.OK, ship.StatusCode);

        var cancel = await admin.PostAsync($"/api/orders/{orderId}/cancel", content: null);

        Assert.Equal(HttpStatusCode.BadRequest, cancel.StatusCode);
    }

    [Fact]
    public async Task Ship_UnknownOrder_ReturnsNotFound()
    {
        var (admin, _) = await factory.RegisterAndAuthenticateAsAdminAsync();

        var response = await admin.PostAsync($"/api/orders/{Guid.NewGuid()}/ship", content: null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
