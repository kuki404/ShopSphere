using System.Net;
using System.Net.Http.Json;
using Shouldly;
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
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var (admin, _) = await factory.RegisterAndAuthenticateAsAdminAsync(ct);
        var create = await admin.PostAsJsonAsync("/api/categories", new CreateCategoryRequest("Original", $"original-{Guid.NewGuid():N}"), ct);
        var category = await create.Content.ReadFromJsonAsync<CategoryDto>(ct);

        var newSlug = $"renamed-{Guid.NewGuid():N}";
        var update = await admin.PutAsJsonAsync($"/api/categories/{category!.Id}", new UpdateCategoryRequest("Renamed", newSlug), ct);

        update.StatusCode.ShouldBe(HttpStatusCode.OK);
        var updated = await update.Content.ReadFromJsonAsync<CategoryDto>(ct);
        updated!.Name.ShouldBe("Renamed");
        updated.Slug.ShouldBe(newSlug);
    }

    [Fact]
    public async Task DeleteCategory_WithProducts_ReturnsConflict()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var (admin, _) = await factory.RegisterAndAuthenticateAsAdminAsync(ct);
        var create = await admin.PostAsJsonAsync("/api/categories", new CreateCategoryRequest("Has Products", $"has-products-{Guid.NewGuid():N}"), ct);
        var category = await create.Content.ReadFromJsonAsync<CategoryDto>(ct);

        var product = await admin.PostAsJsonAsync("/api/products",
            new CreateProductRequest(category!.Id, $"SKU-{Guid.NewGuid():N}"[..12], "Blocker Product", "desc", 9.99m, 1), ct);
        product.StatusCode.ShouldBe(HttpStatusCode.OK);

        var delete = await admin.DeleteAsync($"/api/categories/{category.Id}", ct);

        delete.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task DeleteCategory_AsCustomer_IsForbidden()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var (admin, _) = await factory.RegisterAndAuthenticateAsAdminAsync(ct);
        var create = await admin.PostAsJsonAsync("/api/categories", new CreateCategoryRequest("Deletable", $"deletable-{Guid.NewGuid():N}"), ct);
        var category = await create.Content.ReadFromJsonAsync<CategoryDto>(ct);

        var (customer, _, _) = await factory.RegisterAndAuthenticateAsync(ct);
        var delete = await customer.DeleteAsync($"/api/categories/{category!.Id}", ct);

        delete.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}
