using ShopSphere.Application.Common;
using ShopSphere.Application.Dtos;

namespace ShopSphere.Application.Services;

public interface ICatalogService
{
    Task<IReadOnlyList<CategoryDto>> GetCategoriesAsync(CancellationToken cancellationToken = default);
    Task<Result<CategoryDto>> CreateCategoryAsync(CreateCategoryRequest request, CancellationToken cancellationToken = default);
    Task<Result<CategoryDto>> UpdateCategoryAsync(Guid categoryId, UpdateCategoryRequest request, CancellationToken cancellationToken = default);
    Task<Result> DeleteCategoryAsync(Guid categoryId, CancellationToken cancellationToken = default);

    /// <summary>Public catalog browse — keyset-paginated, active products only, optionally filtered by category and by a free-text search term matched against name, SKU and description.</summary>
    Task<KeysetPagedResult<ProductDto>> BrowseProductsAsync(Guid? categoryId, string? searchTerm, KeysetPagedRequest paging, CancellationToken cancellationToken = default);
    Task<Result<ProductDto>> GetProductByIdAsync(Guid productId, CancellationToken cancellationToken = default);

    /// <summary>Admin listing — offset-paginated, includes inactive products.</summary>
    Task<PagedResult<ProductDto>> AdminListProductsAsync(PagedRequest paging, CancellationToken cancellationToken = default);
    Task<Result<ProductDto>> CreateProductAsync(CreateProductRequest request, CancellationToken cancellationToken = default);
    Task<Result<ProductDto>> UpdateProductAsync(Guid productId, UpdateProductRequest request, CancellationToken cancellationToken = default);
    Task<Result<ProductDto>> UpdateStockAsync(Guid productId, UpdateStockRequest request, CancellationToken cancellationToken = default);
    Task<Result> DeleteProductAsync(Guid productId, CancellationToken cancellationToken = default);
}
