using ShopSphere.Domain.Entities;
using ShopSphere.Domain.Exceptions;

namespace ShopSphere.UnitTests;

public class ProductTests
{
    private static Product CreateProduct(int stock = 10) =>
        Product.Create(Guid.NewGuid(), "SKU-1", "Widget", "A widget.", 9.99m, stock);

    [Fact]
    public void DecrementStock_WithSufficientStock_Succeeds()
    {
        var product = CreateProduct(stock: 10);
        product.DecrementStock(4);

        Assert.Equal(6, product.StockQuantity);
    }

    [Fact]
    public void DecrementStock_ExceedingAvailableStock_ThrowsAndLeavesStockUnchanged()
    {
        var product = CreateProduct(stock: 1);

        Assert.Throws<DomainException>(() => product.DecrementStock(2));
        Assert.Equal(1, product.StockQuantity); // never goes negative, never partially applied
    }

    [Fact]
    public void DecrementStock_ExactlyLastUnit_LeavesZeroStock()
    {
        var product = CreateProduct(stock: 1);
        product.DecrementStock(1);

        Assert.Equal(0, product.StockQuantity);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void DecrementStock_NonPositiveQuantity_Throws(int quantity)
    {
        var product = CreateProduct();
        Assert.Throws<DomainException>(() => product.DecrementStock(quantity));
    }

    [Fact]
    public void Create_WithoutImageUrl_LeavesImageUrlNull()
    {
        Assert.Null(CreateProduct().ImageUrl);
    }

    [Fact]
    public void SetImageUrl_TrimsValueAndTreatsBlankAsNull()
    {
        var product = CreateProduct();

        product.SetImageUrl("  https://cdn.example.com/widget.jpg  ");
        Assert.Equal("https://cdn.example.com/widget.jpg", product.ImageUrl);

        product.SetImageUrl("   ");
        Assert.Null(product.ImageUrl);
    }
}
