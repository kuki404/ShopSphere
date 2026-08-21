using System.Net;
using System.Net.Http.Json;
using ShopSphere.Application.Dtos;

namespace ShopSphere.IntegrationTests;

/// <summary>
/// Pins the CheckoutRequest length constraints that the Checkout page's client-side rules mirror —
/// if a server MaxLength moves, this fails and the form rules should be updated with it.
/// </summary>
[Collection("Integration")]
public class CheckoutValidationTests(ShopSphereWebApplicationFactory factory)
{
    private static CheckoutRequest Valid() => new("Jane Doe", "1 Main St", "Springfield", "62704", "USA");

    private async Task<HttpClient> ClientWithCartAsync()
    {
        var productId = await factory.SeedProductAsync(stock: 10);
        var (client, _, _) = await factory.RegisterAndAuthenticateAsync();
        await client.PostAsJsonAsync("/api/cart/items", new AddCartItemRequest(productId, 1));
        return client;
    }

    public static TheoryData<string, CheckoutRequest> OverlongRequests() => new()
    {
        { "ShippingName", Valid() with { ShippingName = new string('n', 201) } },
        { "ShippingAddressLine", Valid() with { ShippingAddressLine = new string('a', 301) } },
        { "ShippingCity", Valid() with { ShippingCity = new string('c', 101) } },
        { "ShippingPostalCode", Valid() with { ShippingPostalCode = new string('9', 21) } },
        { "ShippingCountry", Valid() with { ShippingCountry = new string('x', 101) } },
    };

    [Theory]
    [MemberData(nameof(OverlongRequests))]
    public async Task Checkout_WithOverlongShippingField_IsRejected(string field, CheckoutRequest request)
    {
        var client = await ClientWithCartAsync();

        var response = await client.PostAsJsonAsync("/api/orders/checkout", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadAsStringAsync();
        Assert.Contains(field, problem, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Checkout_WithFieldsAtTheirMaximumLength_IsAccepted()
    {
        var client = await ClientWithCartAsync();

        var request = Valid() with
        {
            ShippingName = new string('n', 200),
            ShippingAddressLine = new string('a', 300),
            ShippingCity = new string('c', 100),
            ShippingPostalCode = new string('9', 20),
            ShippingCountry = new string('x', 100)
        };

        var response = await client.PostAsJsonAsync("/api/orders/checkout", request);

        response.EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Checkout_WithBlankRequiredField_IsRejected()
    {
        var client = await ClientWithCartAsync();

        var response = await client.PostAsJsonAsync("/api/orders/checkout", Valid() with { ShippingCity = "" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
