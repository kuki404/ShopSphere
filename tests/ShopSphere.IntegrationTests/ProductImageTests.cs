using System.Net;
using System.Net.Http.Json;
using ShopSphere.Application.Dtos;

namespace ShopSphere.IntegrationTests;

/// <summary>Covers ImageUrl round-tripping through create/read/update, including the "clear it again" path.</summary>
[Collection("Integration")]
public class ProductImageTests(ShopSphereWebApplicationFactory factory)
{
    [Fact]
    public async Task CreateProduct_WithImageUrl_RoundTripsThroughBrowseAndDetail()
    {
        var (client, _) = await factory.RegisterAndAuthenticateAsAdminAsync();
        var categoryId = await factory.SeedCategoryAsync();
        const string imageUrl = "https://cdn.example.com/widget.jpg";

        var sku = $"IMG-{Guid.NewGuid():N}"[..12];
        var response = await client.PostAsJsonAsync("/api/products",
            new CreateProductRequest(categoryId, sku, "Imaged Widget", "Has a picture.", 12.50m, 5, imageUrl));
        response.EnsureSuccessStatusCode();

        var created = await response.Content.ReadFromJsonAsync<ProductDto>();
        Assert.NotNull(created);
        Assert.Equal(imageUrl, created!.ImageUrl);

        var fetched = await client.GetFromJsonAsync<ProductDto>($"/api/products/{created.Id}");
        Assert.Equal(imageUrl, fetched!.ImageUrl);
    }

    [Fact]
    public async Task CreateProduct_WithoutImageUrl_LeavesItNull()
    {
        var (client, _) = await factory.RegisterAndAuthenticateAsAdminAsync();
        var productId = await factory.SeedProductAsync();

        var fetched = await client.GetFromJsonAsync<ProductDto>($"/api/products/{productId}");
        Assert.NotNull(fetched);
        Assert.Null(fetched!.ImageUrl);
    }

    [Fact]
    public async Task UpdateProduct_CanSetAndThenClearTheImageUrl()
    {
        var (client, _) = await factory.RegisterAndAuthenticateAsAdminAsync();
        var productId = await factory.SeedProductAsync();
        var product = await client.GetFromJsonAsync<ProductDto>($"/api/products/{productId}");
        Assert.NotNull(product);

        var set = await client.PutAsJsonAsync($"/api/products/{productId}",
            new UpdateProductRequest(product!.CategoryId, product.Name, product.Description, product.Price, true, product.RowVersion, "https://cdn.example.com/updated.png"));
        set.EnsureSuccessStatusCode();
        var updated = await set.Content.ReadFromJsonAsync<ProductDto>();
        Assert.Equal("https://cdn.example.com/updated.png", updated!.ImageUrl);

        var cleared = await client.PutAsJsonAsync($"/api/products/{productId}",
            new UpdateProductRequest(updated.CategoryId, updated.Name, updated.Description, updated.Price, true, updated.RowVersion, null));
        cleared.EnsureSuccessStatusCode();
        var afterClear = await cleared.Content.ReadFromJsonAsync<ProductDto>();
        Assert.Null(afterClear!.ImageUrl);
    }

    [Fact]
    public async Task CreateProduct_WithNonUrlImageValue_IsRejected()
    {
        var (client, _) = await factory.RegisterAndAuthenticateAsAdminAsync();
        var categoryId = await factory.SeedCategoryAsync();

        var response = await client.PostAsJsonAsync("/api/products",
            new CreateProductRequest(categoryId, $"BAD-{Guid.NewGuid():N}"[..12], "Bad Image", "", 1m, 1, "not a url"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
