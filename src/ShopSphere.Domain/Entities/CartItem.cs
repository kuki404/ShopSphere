using ShopSphere.Domain.Exceptions;

namespace ShopSphere.Domain.Entities;

/// <summary>A line in a Cart. No price snapshot here — cart prices are always re-read live from Product (see Cart.AddOrMergeItem / OrderService checkout), only Order/OrderItem snapshot at purchase time.</summary>
public class CartItem
{
    public Guid Id { get; private set; }
    public Guid CartId { get; private set; }
    public Guid ProductId { get; private set; }
    public int Quantity { get; private set; }

    private CartItem()
    {
        // EF Core materialization constructor.
    }

    public static CartItem Create(Guid cartId, Guid productId, int quantity)
    {
        if (quantity <= 0)
        {
            throw new DomainException("Quantity must be positive.");
        }

        return new CartItem
        {
            Id = Guid.NewGuid(),
            CartId = cartId,
            ProductId = productId,
            Quantity = quantity
        };
    }

    public void IncreaseQuantity(int amount)
    {
        if (amount <= 0)
        {
            throw new DomainException("Quantity must be positive.");
        }

        Quantity += amount;
    }

    public void SetQuantity(int quantity)
    {
        if (quantity <= 0)
        {
            throw new DomainException("Quantity must be positive.");
        }

        Quantity = quantity;
    }
}
