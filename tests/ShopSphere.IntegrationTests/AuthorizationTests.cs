using System.Net;
using System.Net.Http.Json;
using Shouldly;
using ShopSphere.Application.Dtos;

namespace ShopSphere.IntegrationTests;

[Collection("Integration")]
public class AuthorizationTests(ShopSphereWebApplicationFactory factory)
{
    private static readonly CheckoutRequest Shipping = new("Jane Doe", "1 Main St", "Springfield", "62704", "USA");

    [Fact]
    public async Task GetOrderById_AsAnotherCustomer_DoesNotLeakOtherUsersOrder()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var productId = await factory.SeedProductAsync(ct, stock: 10);

        var (owner, _, _) = await factory.RegisterAndAuthenticateAsync(ct);
        await owner.PostAsJsonAsync("/api/cart/items", new AddCartItemRequest(productId, 1), ct);
        var checkout = await owner.PostAsJsonAsync("/api/orders/checkout", Shipping, ct);
        var order = await checkout.Content.ReadFromJsonAsync<OrderDto>(ct);

        var (intruder, _, _) = await factory.RegisterAndAuthenticateAsync(ct);
        var response = await intruder.GetAsync($"/api/orders/{order!.Id}", ct);

        // Never a 403 (which would confirm the id is valid but "not yours") — same response shape
        // as a nonexistent order id.
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetOrderById_AsOwner_Succeeds()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var productId = await factory.SeedProductAsync(ct, stock: 10);
        var (client, _, _) = await factory.RegisterAndAuthenticateAsync(ct);
        await client.PostAsJsonAsync("/api/cart/items", new AddCartItemRequest(productId, 1), ct);
        var checkout = await client.PostAsJsonAsync("/api/orders/checkout", Shipping, ct);
        var order = await checkout.Content.ReadFromJsonAsync<OrderDto>(ct);

        var response = await client.GetAsync($"/api/orders/{order!.Id}", ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task GetOrderById_AsAdmin_CanViewAnyOrder()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var productId = await factory.SeedProductAsync(ct, stock: 10);
        var (customer, _, _) = await factory.RegisterAndAuthenticateAsync(ct);
        await customer.PostAsJsonAsync("/api/cart/items", new AddCartItemRequest(productId, 1), ct);
        var checkout = await customer.PostAsJsonAsync("/api/orders/checkout", Shipping, ct);
        var order = await checkout.Content.ReadFromJsonAsync<OrderDto>(ct);

        var (admin, _) = await factory.RegisterAndAuthenticateAsAdminAsync(ct);
        var response = await admin.GetAsync($"/api/orders/{order!.Id}", ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task CreateProduct_AsCustomer_IsForbidden()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var (client, _, _) = await factory.RegisterAndAuthenticateAsync(ct);
        var categoryResponse = await client.PostAsJsonAsync("/api/categories", new CreateCategoryRequest("Test", $"test-{Guid.NewGuid():N}"), ct);

        categoryResponse.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task CreateCategory_AsAdmin_Succeeds()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var (admin, _) = await factory.RegisterAndAuthenticateAsAdminAsync(ct);
        var response = await admin.PostAsJsonAsync("/api/categories", new CreateCategoryRequest("Gadgets", $"gadgets-{Guid.NewGuid():N}"), ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ExportCsv_AsCustomer_IsForbidden()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var (client, _, _) = await factory.RegisterAndAuthenticateAsync(ct);
        var response = await client.GetAsync("/api/orders/export", ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ExportCsv_AsAdmin_ReturnsCsvContent()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var (admin, _) = await factory.RegisterAndAuthenticateAsAdminAsync(ct);
        var response = await admin.GetAsync("/api/orders/export", ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("text/csv");

        var body = await response.Content.ReadAsStringAsync(ct);
        body.ShouldStartWith("OrderNumber,Status,PaymentStatus,TotalAmount,CreatedAtUtc,ShippingName,ShippingCity,ShippingCountry,ItemCount");
    }

    [Fact]
    public async Task AdminListOrders_AsCustomer_IsForbidden()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var (client, _, _) = await factory.RegisterAndAuthenticateAsync(ct);
        var response = await client.GetAsync("/api/orders", ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Cart_WithoutAuthentication_RequiresLogin()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var client = factory.CreateClient();
        var response = await client.GetAsync("/api/cart", ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Catalog_WithoutAuthentication_IsPubliclyBrowsable()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var client = factory.CreateClient();
        var response = await client.GetAsync("/api/categories", ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }
}
