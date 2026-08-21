using ShopSphere.Domain.Common;
using ShopSphere.Domain.Exceptions;

namespace ShopSphere.Domain.Entities;

/// <summary>
/// A sellable item. RowVersion (SQL Server rowversion) is the concurrency token that makes stock
/// decrements at checkout safe under concurrent purchases of the last unit — see
/// OrderService.CheckoutAsync. IsActive is a soft "delisted" flag, distinct from IsDeleted
/// (which the interceptor manages) — a delisted product is still visible in historical orders
/// and still exists for admin editing, it's just hidden from the public catalog.
/// </summary>
public class Product : IAuditable, ISoftDeletable
{
    public Guid Id { get; private set; }
    public Guid CategoryId { get; private set; }
    public Category Category { get; private set; } = null!;
    public string Sku { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;
    public decimal Price { get; private set; }
    public int StockQuantity { get; private set; }
    public bool IsActive { get; private set; } = true;

    /// <summary>Optional absolute URL of the product image. Null means "no image" — the UI renders a neutral placeholder rather than hotlinking anything external.</summary>
    public string? ImageUrl { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public DateTime CreatedAtUtc { get; set; }
    public DateTime? UpdatedAtUtc { get; set; }
    public string? CreatedBy { get; set; }
    public bool IsDeleted { get; set; }
    public DateTime? DeletedAtUtc { get; set; }

    private Product()
    {
        // EF Core materialization constructor.
    }

    public static Product Create(Guid categoryId, string sku, string name, string description, decimal price, int stockQuantity, string? imageUrl = null)
    {
        if (string.IsNullOrWhiteSpace(sku))
        {
            throw new DomainException("SKU is required.");
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            throw new DomainException("Product name is required.");
        }

        if (price < 0)
        {
            throw new DomainException("Price cannot be negative.");
        }

        if (stockQuantity < 0)
        {
            throw new DomainException("Stock quantity cannot be negative.");
        }

        return new Product
        {
            Id = Guid.NewGuid(),
            CategoryId = categoryId,
            Sku = sku.Trim().ToUpperInvariant(),
            Name = name.Trim(),
            Description = description.Trim(),
            Price = price,
            StockQuantity = stockQuantity,
            IsActive = true,
            ImageUrl = Normalize(imageUrl)
        };
    }

    public void UpdateDetails(Guid categoryId, string name, string description, decimal price)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new DomainException("Product name is required.");
        }

        if (price < 0)
        {
            throw new DomainException("Price cannot be negative.");
        }

        CategoryId = categoryId;
        Name = name.Trim();
        Description = description.Trim();
        Price = price;
    }

    public void SetImageUrl(string? imageUrl) => ImageUrl = Normalize(imageUrl);

    private static string? Normalize(string? imageUrl) =>
        string.IsNullOrWhiteSpace(imageUrl) ? null : imageUrl.Trim();

    public void SetActive(bool isActive) => IsActive = isActive;

    public void SetStock(int quantity)
    {
        if (quantity < 0)
        {
            throw new DomainException("Stock quantity cannot be negative.");
        }

        StockQuantity = quantity;
    }

    /// <summary>Decrements stock for a checkout line item. Throws if insufficient — the caller (OrderService) catches this as a "review your cart" condition, never lets stock go negative.</summary>
    public void DecrementStock(int quantity)
    {
        if (quantity <= 0)
        {
            throw new DomainException("Quantity must be positive.");
        }

        if (StockQuantity < quantity)
        {
            throw new DomainException($"Insufficient stock for '{Name}': {StockQuantity} available, {quantity} requested.");
        }

        StockQuantity -= quantity;
    }
}
