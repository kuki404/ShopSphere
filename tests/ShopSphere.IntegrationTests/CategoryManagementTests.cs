using System.Net;
using System.Net.Http.Json;
using ShopSphere.Application.Dtos;

namespace ShopSphere.IntegrationTests;

/// <summary>The category CRUD endpoints themselves predate this test class (see AuthorizationTests for
/// the original create/forbidden coverage) — these exercise the update and delete-conflict paths that
/// the new admin Categories page in ShopSphere.Web now drives.</summary>
[Collection("Integration")]
public class CategoryManagementTests(ShopSphereWebApplicationFactory factory)
{
    [Fact]
    public async Task UpdateCategory_AsAdmin_ChangesNameAndSlug()
    {
        var (admin, _) = await factory.RegisterAndAuthenticateAsAdminAsync();
        var create = await admin.PostAsJsonAsync("/api/categories", new CreateCategoryRequest("Original", $"original-{Guid.NewGuid():N}"));
        var category = await create.Content.ReadFromJsonAsync<CategoryDto>();

        var newSlug = $"renamed-{Guid.NewGuid():N}";
        var update = await admin.PutAsJsonAsync($"/api/categories/{category!.Id}", new UpdateCategoryRequest("Renamed", newSlug));

        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        var updated = await update.Content.ReadFromJsonAsync<CategoryDto>();
        Assert.Equal("Renamed", updated!.Name);
        Assert.Equal(newSlug, updated.Slug);
    }

    [Fact]
    public async Task DeleteCategory_WithProducts_ReturnsConflict()
    {
        var (admin, _) = await factory.RegisterAndAuthenticateAsAdminAsync();
        var create = await admin.PostAsJsonAsync("/api/categories", new CreateCategoryRequest("Has Products", $"has-products-{Guid.NewGuid():N}"));
        var category = await create.Content.ReadFromJsonAsync<CategoryDto>();

        var product = await admin.PostAsJsonAsync("/api/products",
            new CreateProductRequest(category!.Id, $"SKU-{Guid.NewGuid():N}"[..12], "Blocker Product", "desc", 9.99m, 1));
        Assert.Equal(HttpStatusCode.OK, product.StatusCode);

        var delete = await admin.DeleteAsync($"/api/categories/{category.Id}");

        Assert.Equal(HttpStatusCode.Conflict, delete.StatusCode);
    }

    [Fact]
    public async Task DeleteCategory_AsCustomer_IsForbidden()
    {
        var (admin, _) = await factory.RegisterAndAuthenticateAsAdminAsync();
        var create = await admin.PostAsJsonAsync("/api/categories", new CreateCategoryRequest("Deletable", $"deletable-{Guid.NewGuid():N}"));
        var category = await create.Content.ReadFromJsonAsync<CategoryDto>();

        var (customer, _, _) = await factory.RegisterAndAuthenticateAsync();
        var delete = await customer.DeleteAsync($"/api/categories/{category!.Id}");

        Assert.Equal(HttpStatusCode.Forbidden, delete.StatusCode);
    }
}
