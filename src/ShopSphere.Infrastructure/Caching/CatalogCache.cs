using ShopSphere.Application.Dtos;
using Microsoft.Extensions.Caching.Hybrid;

namespace ShopSphere.Infrastructure.Caching;

/// <summary>
/// HybridCache (L1 in-memory + stampede protection) fronting the category list and per-product
/// reads — both read-heavy, rarely-changing. Every entry carries the "catalog" tag, so any
/// product/category write (create/update/delist/delete) invalidates the whole catalog cache in
/// one call rather than trying to enumerate which specific keys might now be stale.
/// </summary>
public class CatalogCache(HybridCache cache)
{
    private const string CatalogTag = "catalog";
    private static readonly HybridCacheEntryOptions Options = new() { Expiration = TimeSpan.FromMinutes(5) };

    public ValueTask<IReadOnlyList<CategoryDto>> GetOrCreateCategoriesAsync(
        Func<CancellationToken, ValueTask<IReadOnlyList<CategoryDto>>> factory,
        CancellationToken cancellationToken) =>
        cache.GetOrCreateAsync("catalog:categories", factory, Options, tags: [CatalogTag], cancellationToken: cancellationToken);

    /// <summary>Called after any Category/Product create/update/delete — the only way stale catalog data would otherwise be served from cache.</summary>
    public Task InvalidateAsync(CancellationToken cancellationToken) =>
        cache.RemoveByTagAsync(CatalogTag, cancellationToken).AsTask();
}
