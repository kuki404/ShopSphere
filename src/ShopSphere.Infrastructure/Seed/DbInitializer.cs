using ShopSphere.Domain.Entities;
using ShopSphere.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ShopSphere.Infrastructure.Seed;

/// <summary>
/// Applies pending migrations and seeds a catalog + a demo Admin and a demo Customer (the
/// Customer gets a little order history) on startup, so `docker compose up` + a fresh clone is
/// enough to get a reviewer clicking through real data with zero typing — see the "Demo login"
/// buttons on the Web app's Login page.
/// </summary>
public static class DbInitializer
{
    public static async Task RunAsync(IServiceProvider services)
    {
        var db = services.GetRequiredService<ShopSphereDbContext>();
        await db.Database.MigrateAsync();

        var roleManager = services.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        foreach (var role in Roles.All)
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                await roleManager.CreateAsync(new IdentityRole<Guid>(role));
            }
        }

        if (await db.Categories.AnyAsync())
        {
            return; // already seeded
        }

        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();

        var electronics = Category.Create("Electronics", "electronics");
        var homeAndKitchen = Category.Create("Home & Kitchen", "home-kitchen");
        var books = Category.Create("Books", "books");
        db.Categories.AddRange(electronics, homeAndKitchen, books);

        var products = new[]
        {
            Product.Create(electronics.Id, "ELEC-001", "Wireless Noise-Cancelling Headphones", "Over-ear Bluetooth headphones with 30-hour battery life and active noise cancellation.", 149.99m, 40),
            Product.Create(electronics.Id, "ELEC-002", "Mechanical Keyboard", "Hot-swappable mechanical keyboard with per-key RGB.", 89.99m, 25),
            Product.Create(electronics.Id, "ELEC-003", "4K Webcam", "1080p60/4K30 USB webcam with autofocus.", 59.99m, 1),
            Product.Create(electronics.Id, "ELEC-004", "Portable SSD 1TB", "USB-C portable SSD, up to 1050MB/s read.", 109.99m, 60),
            Product.Create(homeAndKitchen.Id, "HOME-001", "Ceramic Non-Stick Pan Set", "3-piece ceramic-coated non-stick pan set.", 79.99m, 30),
            Product.Create(homeAndKitchen.Id, "HOME-002", "Electric Kettle", "1.7L stainless steel electric kettle with auto shut-off.", 34.99m, 45),
            Product.Create(homeAndKitchen.Id, "HOME-003", "Standing Desk Mat", "Anti-fatigue standing mat, 20x32in.", 39.99m, 20),
            Product.Create(books.Id, "BOOK-001", "The Pragmatic Programmer", "20th Anniversary Edition.", 44.99m, 50),
            Product.Create(books.Id, "BOOK-002", "Designing Data-Intensive Applications", "The big ideas behind reliable, scalable systems.", 49.99m, 35),
        };
        db.Products.AddRange(products);
        await db.SaveChangesAsync();

        var admin = await CreateUserAsync(userManager, "admin@shopsphere.local", "Demo123!", "Demo Admin", Roles.Admin);
        var customer = await CreateUserAsync(userManager, "customer@shopsphere.local", "Demo123!", "Demo Customer", Roles.Customer);

        db.Carts.Add(Cart.Create(admin.Id));
        var customerCart = Cart.Create(customer.Id);
        db.Carts.Add(customerCart);

        // A little order history for the demo Customer so "My Orders" isn't empty on first look.
        var headphones = products[0];
        var kettle = products[5];
        var order1 = Order.Create(customer.Id, "Demo Customer", "123 Market St", "Springfield", "62704", "USA");
        order1.AddItem(headphones.Id, headphones.Name, headphones.Price, 1);
        order1.AddItem(kettle.Id, kettle.Name, kettle.Price, 2);
        order1.MarkPaid();
        db.Orders.Add(order1);

        var book = products[7];
        var order2 = Order.Create(customer.Id, "Demo Customer", "123 Market St", "Springfield", "62704", "USA");
        order2.AddItem(book.Id, book.Name, book.Price, 1);
        order2.MarkPaid();
        order2.MarkShipped();
        db.Orders.Add(order2);

        await db.SaveChangesAsync();
    }

    private static async Task<ApplicationUser> CreateUserAsync(UserManager<ApplicationUser> userManager, string email, string password, string displayName, string role)
    {
        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            DisplayName = displayName,
            EmailConfirmed = true
        };

        var result = await userManager.CreateAsync(user, password);
        if (!result.Succeeded)
        {
            throw new InvalidOperationException($"Failed to seed demo user {email}: {string.Join(", ", result.Errors.Select(e => e.Description))}");
        }

        await userManager.AddToRoleAsync(user, role);
        return user;
    }
}
