using System.Net.Http.Headers;
using System.Net.Http.Json;
using ShopSphere.Application.Dtos;
using ShopSphere.Domain.Entities;
using ShopSphere.Infrastructure;
using ShopSphere.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ShopSphere.IntegrationTests;

/// <summary>Shared helpers so every test doesn't hand-roll "register a user and get an authenticated HttpClient".</summary>
public static class TestClientExtensions
{
    public static async Task<(HttpClient Client, AuthResponse Auth, string Email)> RegisterAndAuthenticateAsync(
        this ShopSphereWebApplicationFactory factory, CancellationToken ct)
    {
        var client = factory.CreateClient();
        var email = $"user-{Guid.NewGuid():N}@test.local";

        var response = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest(email, "Password123!", "Test User"), ct);
        response.EnsureSuccessStatusCode();

        var auth = (await response.Content.ReadFromJsonAsync<AuthResponse>(ct))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return (client, auth, email);
    }

    /// <summary>Registers a Customer and promotes it to the Admin role directly in the DB (no product feature grants Admin — it's seed-only), then re-logs-in so the returned token actually carries the Admin role claim.</summary>
    public static async Task<(HttpClient Client, AuthResponse Auth)> RegisterAndAuthenticateAsAdminAsync(
        this ShopSphereWebApplicationFactory factory, CancellationToken ct)
    {
        var email = $"admin-{Guid.NewGuid():N}@test.local";
        var bootstrapClient = factory.CreateClient();
        var register = await bootstrapClient.PostAsJsonAsync("/api/auth/register", new RegisterRequest(email, "Password123!", "Test Admin"), ct);
        register.EnsureSuccessStatusCode();

        using (var scope = factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await userManager.FindByEmailAsync(email);
            await userManager.AddToRoleAsync(user!, Roles.Admin);
        }

        var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, "Password123!"), ct);
        login.EnsureSuccessStatusCode();
        var auth = (await login.Content.ReadFromJsonAsync<AuthResponse>(ct))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);

        return (client, auth);
    }

    /// <summary>Seeds a standalone category directly via the DbContext, for tests that create their own products through the Admin API.</summary>
    public static async Task<Guid> SeedCategoryAsync(this ShopSphereWebApplicationFactory factory, CancellationToken ct)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ShopSphereDbContext>();

        var category = Category.Create($"Category-{Guid.NewGuid():N}", $"cat-{Guid.NewGuid():N}");
        db.Categories.Add(category);
        await db.SaveChangesAsync(ct);
        return category.Id;
    }

    /// <summary>Seeds a category + a product directly via the DbContext — a test-only shortcut so tests don't all have to go through the Admin HTTP endpoints just to get catalog fixture data.</summary>
    public static async Task<Guid> SeedProductAsync(
        this ShopSphereWebApplicationFactory factory, CancellationToken ct, int stock = 10, decimal price = 19.99m,
        string name = "Test Product", string description = "A product for tests.")
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ShopSphereDbContext>();

        var category = Category.Create($"Category-{Guid.NewGuid():N}", $"cat-{Guid.NewGuid():N}");
        db.Categories.Add(category);

        var product = Product.Create(category.Id, $"SKU-{Guid.NewGuid():N}"[..12], name, description, price, stock);
        db.Products.Add(product);

        await db.SaveChangesAsync(ct);
        return product.Id;
    }
}
