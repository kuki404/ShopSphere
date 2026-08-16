using ShopSphere.Domain.Entities;
using ShopSphere.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace ShopSphere.Infrastructure;

public class ShopSphereDbContext(DbContextOptions<ShopSphereDbContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Cart> Carts => Set<Cart>();
    public DbSet<CartItem> CartItems => Set<CartItem>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.ApplyConfigurationsFromAssembly(typeof(ShopSphereDbContext).Assembly);

        // Categories don't carry their own IsDeleted-filtered query directly in the entity
        // configuration (kept there for Product); mirrored here so both soft-deletable aggregates
        // are covered from one obvious place.
        builder.Entity<Category>().HasQueryFilter(c => !c.IsDeleted);
    }
}
