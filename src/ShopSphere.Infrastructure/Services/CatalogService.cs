using ShopSphere.Application.Common;
using ShopSphere.Application.Dtos;
using ShopSphere.Application.Mapping;
using ShopSphere.Application.Services;
using ShopSphere.Domain.Entities;
using ShopSphere.Infrastructure.Caching;
using ShopSphere.Infrastructure.Query;
using Microsoft.EntityFrameworkCore;

namespace ShopSphere.Infrastructure.Services;

/// <summary>Injects ShopSphereDbContext directly — no repository layer.</summary>
public class CatalogService(ShopSphereDbContext db, CatalogCache cache) : ICatalogService
{
    private const string LikeEscapeCharacter = "\\";

    private static string EscapeLikePattern(string term) =>
        term.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_").Replace("[", "\\[");

    public Task<IReadOnlyList<CategoryDto>> GetCategoriesAsync(CancellationToken cancellationToken = default) =>
        cache.GetOrCreateCategoriesAsync(async ct =>
        {
            var categories = await db.Categories.AsNoTracking()
                .OrderBy(c => c.Name)
                .Select(CatalogProjections.ToCategoryDto)
                .ToListAsync(ct);
            return (IReadOnlyList<CategoryDto>)categories;
        }, cancellationToken).AsTask();

    public async Task<Result<CategoryDto>> CreateCategoryAsync(CreateCategoryRequest request, CancellationToken cancellationToken = default)
    {
        if (await db.Categories.AnyAsync(c => c.Slug == request.Slug.ToLower(), cancellationToken))
        {
            return Result<CategoryDto>.Failure("A category with that slug already exists.", ResultErrorType.Conflict);
        }

        var category = Category.Create(request.Name, request.Slug);
        db.Categories.Add(category);
        await db.SaveChangesAsync(cancellationToken);
        await cache.InvalidateAsync(cancellationToken);

        return Result<CategoryDto>.Success(new CategoryDto(category.Id, category.Name, category.Slug, 0));
    }

    public async Task<Result<CategoryDto>> UpdateCategoryAsync(Guid categoryId, UpdateCategoryRequest request, CancellationToken cancellationToken = default)
    {
        var category = await db.Categories.FirstOrDefaultAsync(c => c.Id == categoryId, cancellationToken);
        if (category is null)
        {
            return Result<CategoryDto>.Failure("Category not found.", ResultErrorType.NotFound);
        }

        category.Rename(request.Name, request.Slug);
        await db.SaveChangesAsync(cancellationToken);
        await cache.InvalidateAsync(cancellationToken);

        var productCount = await db.Products.CountAsync(p => p.CategoryId == categoryId, cancellationToken);
        return Result<CategoryDto>.Success(new CategoryDto(category.Id, category.Name, category.Slug, productCount));
    }

    public async Task<Result> DeleteCategoryAsync(Guid categoryId, CancellationToken cancellationToken = default)
    {
        var category = await db.Categories.FirstOrDefaultAsync(c => c.Id == categoryId, cancellationToken);
        if (category is null)
        {
            return Result.Failure("Category not found.", ResultErrorType.NotFound);
        }

        if (await db.Products.AnyAsync(p => p.CategoryId == categoryId, cancellationToken))
        {
            return Result.Failure("Cannot delete a category that still has products. Move or delete its products first.", ResultErrorType.Conflict);
        }

        db.Categories.Remove(category); // rewritten to a soft delete by AuditableSaveChangesInterceptor
        await db.SaveChangesAsync(cancellationToken);
        await cache.InvalidateAsync(cancellationToken);

        return Result.Success();
    }

    public async Task<KeysetPagedResult<ProductDto>> BrowseProductsAsync(Guid? categoryId, string? searchTerm, KeysetPagedRequest paging, CancellationToken cancellationToken = default)
    {
        var pageSize = Math.Min(paging.PageSize, KeysetPagedRequest.MaxPageSize);

        // Keyset ("seek") pagination on (CreatedAtUtc, Id): every page asks "give me rows after
        // this exact point", so there is no OFFSET row-skipping cost as the catalog grows, and
        // results stay stable even if a product is inserted while the caller pages through —
        // unlike Skip/Take, a keyset page can never duplicate or drop a row because of a concurrent
        // insert. Id is the tiebreaker for rows sharing the same CreatedAtUtc tick.
        var query = db.Products.AsNoTracking().Where(p => p.IsActive);
        if (categoryId is not null)
        {
            query = query.Where(p => p.CategoryId == categoryId);
        }

        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            // EF.Functions.Like translates to a SQL LIKE, so the match runs server-side (no client
            // evaluation). The column collation is SQL Server's default case-insensitive one, so
            // "head" matches "Headphones". Escaping the LIKE wildcards keeps a literal '%' or '_'
            // in the user's term from turning into a wildcard.
            var pattern = $"%{EscapeLikePattern(searchTerm.Trim())}%";
            query = query.Where(p =>
                EF.Functions.Like(p.Name, pattern, LikeEscapeCharacter) ||
                EF.Functions.Like(p.Sku, pattern, LikeEscapeCharacter) ||
                EF.Functions.Like(p.Description, pattern, LikeEscapeCharacter));
        }

        if (paging.LastCreatedAtUtc is { } lastCreated && paging.LastId is { } lastId)
        {
            query = query.Where(p => p.CreatedAtUtc > lastCreated || (p.CreatedAtUtc == lastCreated && p.Id.CompareTo(lastId) > 0));
        }

        var items = await query
            .OrderBy(p => p.CreatedAtUtc).ThenBy(p => p.Id)
            .Take(pageSize + 1) // fetch one extra row to know if there's a next page without a second query
            .Select(CatalogProjections.ToProductDto)
            .ToListAsync(cancellationToken);

        var hasMore = items.Count > pageSize;
        if (hasMore)
        {
            items.RemoveAt(items.Count - 1);
        }

        var last = items.Count > 0 ? items[^1] : null;
        return new KeysetPagedResult<ProductDto>(items, hasMore, last?.CreatedAtUtc, last?.Id);
    }

    public async Task<Result<ProductDto>> GetProductByIdAsync(Guid productId, CancellationToken cancellationToken = default)
    {
        var dto = await db.Products.AsNoTracking().Where(p => p.Id == productId).Select(CatalogProjections.ToProductDto).FirstOrDefaultAsync(cancellationToken);
        return dto is null ? Result<ProductDto>.Failure("Product not found.", ResultErrorType.NotFound) : Result<ProductDto>.Success(dto);
    }

    public Task<PagedResult<ProductDto>> AdminListProductsAsync(PagedRequest paging, CancellationToken cancellationToken = default) =>
        db.Products.AsNoTracking().OrderByDescending(p => p.CreatedAtUtc).ToPagedResultAsync(CatalogProjections.ToProductDto, paging, cancellationToken);

    public async Task<Result<ProductDto>> CreateProductAsync(CreateProductRequest request, CancellationToken cancellationToken = default)
    {
        var categoryExists = await db.Categories.AnyAsync(c => c.Id == request.CategoryId, cancellationToken);
        if (!categoryExists)
        {
            return Result<ProductDto>.Failure("Category not found.", ResultErrorType.NotFound);
        }

        if (await db.Products.AnyAsync(p => p.Sku == request.Sku.ToUpper(), cancellationToken))
        {
            return Result<ProductDto>.Failure("A product with that SKU already exists.", ResultErrorType.Conflict);
        }

        var product = Product.Create(request.CategoryId, request.Sku, request.Name, request.Description, request.Price, request.StockQuantity, request.ImageUrl);
        db.Products.Add(product);
        await db.SaveChangesAsync(cancellationToken);
        await cache.InvalidateAsync(cancellationToken);

        return await GetProductByIdAsync(product.Id, cancellationToken);
    }

    public async Task<Result<ProductDto>> UpdateProductAsync(Guid productId, UpdateProductRequest request, CancellationToken cancellationToken = default)
    {
        var product = await db.Products.FirstOrDefaultAsync(p => p.Id == productId, cancellationToken);
        if (product is null)
        {
            return Result<ProductDto>.Failure("Product not found.", ResultErrorType.NotFound);
        }

        db.Entry(product).Property(p => p.RowVersion).OriginalValue = request.RowVersion;
        product.UpdateDetails(request.CategoryId, request.Name, request.Description, request.Price);
        product.SetActive(request.IsActive);
        product.SetImageUrl(request.ImageUrl);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result<ProductDto>.Failure("This product was changed by someone else. Reload and try again.", ResultErrorType.Conflict);
        }

        await cache.InvalidateAsync(cancellationToken);
        return await GetProductByIdAsync(productId, cancellationToken);
    }

    public async Task<Result<ProductDto>> UpdateStockAsync(Guid productId, UpdateStockRequest request, CancellationToken cancellationToken = default)
    {
        var product = await db.Products.FirstOrDefaultAsync(p => p.Id == productId, cancellationToken);
        if (product is null)
        {
            return Result<ProductDto>.Failure("Product not found.", ResultErrorType.NotFound);
        }

        db.Entry(product).Property(p => p.RowVersion).OriginalValue = request.RowVersion;
        product.SetStock(request.StockQuantity);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result<ProductDto>.Failure("This product's stock was changed by someone else. Reload and try again.", ResultErrorType.Conflict);
        }

        await cache.InvalidateAsync(cancellationToken);
        return await GetProductByIdAsync(productId, cancellationToken);
    }

    public async Task<Result> DeleteProductAsync(Guid productId, CancellationToken cancellationToken = default)
    {
        var product = await db.Products.FirstOrDefaultAsync(p => p.Id == productId, cancellationToken);
        if (product is null)
        {
            return Result.Failure("Product not found.", ResultErrorType.NotFound);
        }

        db.Products.Remove(product); // rewritten to a soft delete by AuditableSaveChangesInterceptor — historical OrderItem snapshots stay intact
        await db.SaveChangesAsync(cancellationToken);
        await cache.InvalidateAsync(cancellationToken);

        return Result.Success();
    }
}
