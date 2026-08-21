using System.Linq.Expressions;
using ShopSphere.Application.Dtos;
using ShopSphere.Domain.Entities;

namespace ShopSphere.Application.Mapping;

/// <summary>Static Expression&lt;Func&lt;TEntity,TDto&gt;&gt; projections — translated by EF Core into a SQL-side SELECT, never a full entity materialization followed by an in-memory map.</summary>
public static class CatalogProjections
{
    public static readonly Expression<Func<Category, CategoryDto>> ToCategoryDto =
        c => new CategoryDto(c.Id, c.Name, c.Slug, c.Products.Count(p => !p.IsDeleted));

    public static readonly Expression<Func<Product, ProductDto>> ToProductDto =
        p => new ProductDto(p.Id, p.CategoryId, p.Category.Name, p.Sku, p.Name, p.Description, p.Price, p.StockQuantity, p.IsActive, p.ImageUrl, p.CreatedAtUtc, p.RowVersion);
}
