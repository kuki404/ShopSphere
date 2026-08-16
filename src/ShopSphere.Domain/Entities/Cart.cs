namespace ShopSphere.Domain.Entities;

/// <summary>One Cart per User (login required to add to cart — no anonymous/session carts, kept simple per spec).</summary>
public class Cart
{
    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }

    public List<CartItem> Items { get; private set; } = [];

    private Cart()
    {
        // EF Core materialization constructor.
    }

    public static Cart Create(Guid userId) => new()
    {
        Id = Guid.NewGuid(),
        UserId = userId
    };

    /// <summary>Adding an already-in-cart product increases its quantity instead of creating a duplicate row — the core cart-merge invariant covered by CartMergeTests.</summary>
    public CartItem AddOrMergeItem(Guid productId, int quantity)
    {
        var existing = Items.FirstOrDefault(i => i.ProductId == productId);
        if (existing is not null)
        {
            existing.IncreaseQuantity(quantity);
            return existing;
        }

        var item = CartItem.Create(Id, productId, quantity);
        Items.Add(item);
        return item;
    }

    public void RemoveItem(Guid productId) => Items.RemoveAll(i => i.ProductId == productId);

    public void Clear() => Items.Clear();
}
