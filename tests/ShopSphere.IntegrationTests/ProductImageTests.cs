using System.Net;
using System.Net.Http.Json;
using Shouldly;
using ShopSphere.Application.Dtos;

namespace ShopSphere.IntegrationTests;

/// <summary>Covers ImageUrl round-tripping through create/read/update, including the "clear it again" path.</summary>
[Collection("Integration")]
public class ProductImageTests(ShopSphereWebApplicationFactory factory)
{
    [Fact]
    public async Task CreateProduct_WithImageUrl_RoundTripsThroughBrowseAndDetail()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var (client, _) = await factory.RegisterAndAuthenticateAsAdminAsync(ct);
        var categoryId = await factory.SeedCategoryAsync(ct);
        const string imageUrl = "https://cdn.example.com/widget.jpg";

        var sku = $"IMG-{Guid.NewGuid():N}"[..12];
        var response = await client.PostAsJsonAsync("/api/products",
            new CreateProductRequest(categoryId, sku, "Imaged Widget", "Has a picture.", 12.50m, 5, imageUrl), ct);
        response.EnsureSuccessStatusCode();

        var created = await response.Content.ReadFromJsonAsync<ProductDto>(ct);
        created.ShouldNotBeNull();
        created!.ImageUrl.ShouldBe(imageUrl);

        var fetched = await client.GetFromJsonAsync<ProductDto>($"/api/products/{created.Id}", ct);
        fetched!.ImageUrl.ShouldBe(imageUrl);
    }

    [Fact]
    public async Task CreateProduct_WithoutImageUrl_LeavesItNull()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var (client, _) = await factory.RegisterAndAuthenticateAsAdminAsync(ct);
        var productId = await factory.SeedProductAsync(ct);

        var fetched = await client.GetFromJsonAsync<ProductDto>($"/api/products/{productId}", ct);
        fetched.ShouldNotBeNull();
        fetched!.ImageUrl.ShouldBeNull();
    }

    [Fact]
    public async Task UpdateProduct_CanSetAndThenClearTheImageUrl()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var (client, _) = await factory.RegisterAndAuthenticateAsAdminAsync(ct);
        var productId = await factory.SeedProductAsync(ct);
        var product = await client.GetFromJsonAsync<ProductDto>($"/api/products/{productId}", ct);
        product.ShouldNotBeNull();

        var set = await client.PutAsJsonAsync($"/api/products/{productId}",
            new UpdateProductRequest(product!.CategoryId, product.Name, product.Description, product.Price, true, product.RowVersion, "https://cdn.example.com/updated.png"), ct);
        set.EnsureSuccessStatusCode();
        var updated = await set.Content.ReadFromJsonAsync<ProductDto>(ct);
        updated!.ImageUrl.ShouldBe("https://cdn.example.com/updated.png");

        var cleared = await client.PutAsJsonAsync($"/api/products/{productId}",
            new UpdateProductRequest(updated.CategoryId, updated.Name, updated.Description, updated.Price, true, updated.RowVersion, null), ct);
        cleared.EnsureSuccessStatusCode();
        var afterClear = await cleared.Content.ReadFromJsonAsync<ProductDto>(ct);
        afterClear!.ImageUrl.ShouldBeNull();
    }

    [Fact]
    public async Task CreateProduct_WithNonUrlImageValue_IsRejected()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var (client, _) = await factory.RegisterAndAuthenticateAsAdminAsync(ct);
        var categoryId = await factory.SeedCategoryAsync(ct);

        var response = await client.PostAsJsonAsync("/api/products",
            new CreateProductRequest(categoryId, $"BAD-{Guid.NewGuid():N}"[..12], "Bad Image", "", 1m, 1, "not a url"), ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }
}
