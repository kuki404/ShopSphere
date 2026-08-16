using System.Net;
using System.Net.Http.Json;
using ShopSphere.Application.Dtos;

namespace ShopSphere.IntegrationTests;

[Collection("Integration")]
public class AuthorizationTests(ShopSphereWebApplicationFactory factory)
{
    private static readonly CheckoutRequest Shipping = new("Jane Doe", "1 Main St", "Springfield", "62704", "USA");

    [Fact]
    public async Task GetOrderById_AsAnotherCustomer_DoesNotLeakOtherUsersOrder()
    {
        var productId = await factory.SeedProductAsync(stock: 10);

        var (owner, _, _) = await factory.RegisterAndAuthenticateAsync();
        await owner.PostAsJsonAsync("/api/cart/items", new AddCartItemRequest(productId, 1));
        var checkout = await owner.PostAsJsonAsync("/api/orders/checkout", Shipping);
        var order = await checkout.Content.ReadFromJsonAsync<OrderDto>();

        var (intruder, _, _) = await factory.RegisterAndAuthenticateAsync();
        var response = await intruder.GetAsync($"/api/orders/{order!.Id}");

        // Never a 403 (which would confirm the id is valid but "not yours") — same response shape
        // as a nonexistent order id.
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetOrderById_AsOwner_Succeeds()
    {
        var productId = await factory.SeedProductAsync(stock: 10);
        var (client, _, _) = await factory.RegisterAndAuthenticateAsync();
        await client.PostAsJsonAsync("/api/cart/items", new AddCartItemRequest(productId, 1));
        var checkout = await client.PostAsJsonAsync("/api/orders/checkout", Shipping);
        var order = await checkout.Content.ReadFromJsonAsync<OrderDto>();

        var response = await client.GetAsync($"/api/orders/{order!.Id}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task GetOrderById_AsAdmin_CanViewAnyOrder()
    {
        var productId = await factory.SeedProductAsync(stock: 10);
        var (customer, _, _) = await factory.RegisterAndAuthenticateAsync();
        await customer.PostAsJsonAsync("/api/cart/items", new AddCartItemRequest(productId, 1));
        var checkout = await customer.PostAsJsonAsync("/api/orders/checkout", Shipping);
        var order = await checkout.Content.ReadFromJsonAsync<OrderDto>();

        var (admin, _) = await factory.RegisterAndAuthenticateAsAdminAsync();
        var response = await admin.GetAsync($"/api/orders/{order!.Id}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task CreateProduct_AsCustomer_IsForbidden()
    {
        var (client, _, _) = await factory.RegisterAndAuthenticateAsync();
        var categoryResponse = await client.PostAsJsonAsync("/api/categories", new CreateCategoryRequest("Test", $"test-{Guid.NewGuid():N}"));

        Assert.Equal(HttpStatusCode.Forbidden, categoryResponse.StatusCode);
    }

    [Fact]
    public async Task CreateCategory_AsAdmin_Succeeds()
    {
        var (admin, _) = await factory.RegisterAndAuthenticateAsAdminAsync();
        var response = await admin.PostAsJsonAsync("/api/categories", new CreateCategoryRequest("Gadgets", $"gadgets-{Guid.NewGuid():N}"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task ExportCsv_AsCustomer_IsForbidden()
    {
        var (client, _, _) = await factory.RegisterAndAuthenticateAsync();
        var response = await client.GetAsync("/api/orders/export");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task ExportCsv_AsAdmin_ReturnsCsvContent()
    {
        var (admin, _) = await factory.RegisterAndAuthenticateAsAdminAsync();
        var response = await admin.GetAsync("/api/orders/export");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/csv", response.Content.Headers.ContentType?.MediaType);

        var body = await response.Content.ReadAsStringAsync();
        Assert.StartsWith("OrderNumber,Status,PaymentStatus,TotalAmount,CreatedAtUtc,ShippingName,ShippingCity,ShippingCountry,ItemCount", body);
    }

    [Fact]
    public async Task AdminListOrders_AsCustomer_IsForbidden()
    {
        var (client, _, _) = await factory.RegisterAndAuthenticateAsync();
        var response = await client.GetAsync("/api/orders");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Cart_WithoutAuthentication_RequiresLogin()
    {
        var client = factory.CreateClient();
        var response = await client.GetAsync("/api/cart");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Catalog_WithoutAuthentication_IsPubliclyBrowsable()
    {
        var client = factory.CreateClient();
        var response = await client.GetAsync("/api/categories");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
