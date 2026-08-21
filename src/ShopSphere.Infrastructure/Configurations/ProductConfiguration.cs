using ShopSphere.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ShopSphere.Infrastructure.Configurations;

public class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.ToTable("Products");
        builder.HasKey(p => p.Id);

        builder.Property(p => p.Sku).HasMaxLength(40).IsRequired();
        builder.Property(p => p.Name).HasMaxLength(200).IsRequired();
        builder.Property(p => p.Description).HasMaxLength(4000);
        builder.Property(p => p.ImageUrl).HasMaxLength(500);
        builder.Property(p => p.Price).HasColumnType("decimal(18,2)");

        builder.HasOne(p => p.Category).WithMany(c => c.Products).HasForeignKey(p => p.CategoryId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(p => p.Sku).IsUnique();

        // Backs the public catalog browse query (CatalogService.BrowseProductsAsync: filter
        // IsActive + optional CategoryId) — the two predicates every "browse" request actually uses.
        builder.HasIndex(p => new { p.IsActive, p.CategoryId });

        // Backs keyset pagination's ORDER BY (CreatedAtUtc, Id) continuation — a composite index
        // matching the exact sort/continuation columns means no separate sort step per page.
        builder.HasIndex(p => new { p.CreatedAtUtc, p.Id });

        builder.Property(p => p.RowVersion).IsRowVersion();

        // Soft-delete global query filter (see ShopSphereDbContext.OnModelCreating).
        builder.HasQueryFilter(p => !p.IsDeleted);
    }
}
