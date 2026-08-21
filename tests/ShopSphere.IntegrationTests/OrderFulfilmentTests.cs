using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using Shouldly;
using ShopSphere.Application.Dtos;
using ShopSphere.Domain.Enums;
using ShopSphere.Infrastructure;
using ShopSphere.Infrastructure.Identity;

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

    /// <summary>
    /// Before TimeProvider, AuditableSaveChangesInterceptor stamped UpdatedAtUtc from real
    /// DateTime.UtcNow — asserting the exact instant a MarkShipped transition was persisted was
    /// impossible to do deterministically (only "close to DateTime.UtcNow, within a tolerance").
    /// Here we swap in a FakeTimeProvider for a one-off host, advance it two days forward, ship the
    /// order, and assert the persisted UpdatedAtUtc equals that later instant exactly — a genuine
    /// proof the interceptor is driven by the injected clock end-to-end (DI -> interceptor ->
    /// SaveChanges), not by whatever the real wall clock happens to read.
    ///
    /// The fake clock starts at the REAL current instant (not an arbitrary date) and every
    /// register/login happens before it is advanced: JwtBearer validates token lifetime against
    /// the real system clock (a separate concern from this app's own injected TimeProvider), so a
    /// token minted while the fake clock is far from real time would be rejected as not-yet-valid
    /// or already-expired. Advancing the clock only AFTER the admin token is already issued avoids
    /// that — the already-issued token stays valid for the (real-time-fast) remainder of the test.
    /// </summary>
    [Fact]
    public async Task Ship_StampsUpdatedAtUtc_FromControlledClock()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;

        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);

        await using var fakeClockFactory = factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(clock);
            }));

        var productId = await factory.SeedProductAsync(ct, stock: 10);

        // Inline register/login against the fake-clock host (TestClientExtensions' helpers are
        // typed to ShopSphereWebApplicationFactory, not the base WebApplicationFactory<Program>
        // WithWebHostBuilder returns for this one-off host).
        var client = fakeClockFactory.CreateClient();
        var customerEmail = $"user-{Guid.NewGuid():N}@test.local";
        var register = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest(customerEmail, "Password123!", "Test User"), ct);
        register.EnsureSuccessStatusCode();
        var customerAuth = (await register.Content.ReadFromJsonAsync<AuthResponse>(ct))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", customerAuth.AccessToken);

        var addToCart = await client.PostAsJsonAsync("/api/cart/items", new AddCartItemRequest(productId, 1), ct);
        addToCart.EnsureSuccessStatusCode();
        var checkout = await client.PostAsJsonAsync("/api/orders/checkout", Shipping, ct);
        checkout.EnsureSuccessStatusCode();
        var order = await checkout.Content.ReadFromJsonAsync<OrderDto>(ct);

        var adminEmail = $"admin-{Guid.NewGuid():N}@test.local";
        var registerAdmin = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest(adminEmail, "Password123!", "Test Admin"), ct);
        registerAdmin.EnsureSuccessStatusCode();
        using (var scope = fakeClockFactory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var adminUser = await userManager.FindByEmailAsync(adminEmail);
            await userManager.AddToRoleAsync(adminUser!, Roles.Admin);
        }

        var admin = fakeClockFactory.CreateClient();
        var loginAdmin = await admin.PostAsJsonAsync("/api/auth/login", new LoginRequest(adminEmail, "Password123!"), ct);
        loginAdmin.EnsureSuccessStatusCode();
        var adminAuth = (await loginAdmin.Content.ReadFromJsonAsync<AuthResponse>(ct))!;
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminAuth.AccessToken);

        // Only NOW, with every token already issued and validated against the real clock, advance
        // the fake clock two days forward. UpdatedAtUtc should land exactly on this later instant.
        var shippedAt = clock.GetUtcNow().AddDays(2).AddHours(3);
        clock.SetUtcNow(shippedAt);

        var ship = await admin.PostAsync($"/api/orders/{order!.Id}/ship", content: null, ct);
        ship.StatusCode.ShouldBe(HttpStatusCode.OK);

        using var verifyScope = fakeClockFactory.Services.CreateScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<ShopSphereDbContext>();
        var persisted = await db.Orders.AsNoTracking().FirstAsync(o => o.Id == order.Id, ct);

        persisted.UpdatedAtUtc.ShouldBe(shippedAt.UtcDateTime);
    }
}
