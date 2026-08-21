using Shouldly;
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

        cart.Items.Count.ShouldBe(1);
        cart.Items[0].Quantity.ShouldBe(2);
    }

    [Fact]
    public void AddOrMergeItem_AlreadyInCart_IncreasesQuantityInsteadOfDuplicatingRow()
    {
        var cart = Cart.Create(Guid.NewGuid());
        var productId = Guid.NewGuid();

        cart.AddOrMergeItem(productId, 2);
        cart.AddOrMergeItem(productId, 3);

        cart.Items.Count.ShouldBe(1); // still exactly one row for this product
        cart.Items[0].Quantity.ShouldBe(5);
    }

    [Fact]
    public void AddOrMergeItem_DifferentProducts_KeepsSeparateLines()
    {
        var cart = Cart.Create(Guid.NewGuid());

        cart.AddOrMergeItem(Guid.NewGuid(), 1);
        cart.AddOrMergeItem(Guid.NewGuid(), 1);

        cart.Items.Count.ShouldBe(2);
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

        cart.Items.Count.ShouldBe(1);
        cart.Items[0].ProductId.ShouldBe(keep);
    }

    [Fact]
    public void Clear_RemovesAllItems()
    {
        var cart = Cart.Create(Guid.NewGuid());
        cart.AddOrMergeItem(Guid.NewGuid(), 1);
        cart.AddOrMergeItem(Guid.NewGuid(), 2);

        cart.Clear();

        cart.Items.ShouldBeEmpty();
    }
}
