using System.ComponentModel.DataAnnotations;

namespace ShopSphere.Application.Dtos;

public record CategoryDto(Guid Id, string Name, string Slug, int ProductCount);

public record CreateCategoryRequest([Required, MaxLength(100)] string Name, [Required, MaxLength(120)] string Slug);

public record UpdateCategoryRequest([Required, MaxLength(100)] string Name, [Required, MaxLength(120)] string Slug);

public record ProductDto(
    Guid Id,
    Guid CategoryId,
    string CategoryName,
    string Sku,
    string Name,
    string Description,
    decimal Price,
    int StockQuantity,
    bool IsActive,
    string? ImageUrl,
    DateTime CreatedAtUtc,
    byte[] RowVersion);

public record CreateProductRequest(
    [Required] Guid CategoryId,
    [Required, MaxLength(40)] string Sku,
    [Required, MaxLength(200)] string Name,
    [MaxLength(4000)] string Description,
    [Range(0, double.MaxValue)] decimal Price,
    [Range(0, int.MaxValue)] int StockQuantity,
    [MaxLength(500), Url] string? ImageUrl = null);

public record UpdateProductRequest(
    [Required] Guid CategoryId,
    [Required, MaxLength(200)] string Name,
    [MaxLength(4000)] string Description,
    [Range(0, double.MaxValue)] decimal Price,
    bool IsActive,
    [Required] byte[] RowVersion,
    [MaxLength(500), Url] string? ImageUrl = null);

public record UpdateStockRequest([Range(0, int.MaxValue)] int StockQuantity, [Required] byte[] RowVersion);
