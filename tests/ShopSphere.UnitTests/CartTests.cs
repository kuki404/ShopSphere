using ShopSphere.Domain.Entities;

namespace ShopSphere.UnitTests;

public class CartTests
{
    [Fact]
    public void AddOrMergeItem_NewProduct_AddsALine()
    {
        var cart = Cart.Create(Guid.NewGuid());
        var productId = Guid.NewGuid();

        cart.AddOrMergeItem(productId, 2);

        Assert.Single(cart.Items);
        Assert.Equal(2, cart.Items[0].Quantity);
    }

    [Fact]
    public void AddOrMergeItem_AlreadyInCart_IncreasesQuantityInsteadOfDuplicatingRow()
    {
        var cart = Cart.Create(Guid.NewGuid());
        var productId = Guid.NewGuid();

        cart.AddOrMergeItem(productId, 2);
        cart.AddOrMergeItem(productId, 3);

        var item = Assert.Single(cart.Items); // still exactly one row for this product
        Assert.Equal(5, item.Quantity);
    }

    [Fact]
    public void AddOrMergeItem_DifferentProducts_KeepsSeparateLines()
    {
        var cart = Cart.Create(Guid.NewGuid());

        cart.AddOrMergeItem(Guid.NewGuid(), 1);
        cart.AddOrMergeItem(Guid.NewGuid(), 1);

        Assert.Equal(2, cart.Items.Count);
    }

    [Fact]
    public void RemoveItem_RemovesOnlyThatProductsLine()
    {
        var cart = Cart.Create(Guid.NewGuid());
        var keep = Guid.NewGuid();
        var remove = Guid.NewGuid();
        cart.AddOrMergeItem(keep, 1);
        cart.AddOrMergeItem(remove, 1);

        cart.RemoveItem(remove);

        var remaining = Assert.Single(cart.Items);
        Assert.Equal(keep, remaining.ProductId);
    }

    [Fact]
    public void Clear_RemovesAllItems()
    {
        var cart = Cart.Create(Guid.NewGuid());
        cart.AddOrMergeItem(Guid.NewGuid(), 1);
        cart.AddOrMergeItem(Guid.NewGuid(), 2);

        cart.Clear();

        Assert.Empty(cart.Items);
    }
}
