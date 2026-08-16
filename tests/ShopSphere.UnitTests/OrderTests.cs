using ShopSphere.Domain.Entities;
using ShopSphere.Domain.Enums;

namespace ShopSphere.UnitTests;

public class OrderTests
{
    [Fact]
    public void AddItem_RecalculatesTotal_AsSumOfLineTotals()
    {
        var order = Order.Create(Guid.NewGuid(), "Jane Doe", "1 Main St", "Springfield", "62704", "USA");

        order.AddItem(Guid.NewGuid(), "Widget", 9.99m, 3);
        order.AddItem(Guid.NewGuid(), "Gadget", 25.00m, 1);

        Assert.Equal(9.99m * 3 + 25.00m, order.TotalAmount);
    }

    [Fact]
    public void AddItem_LaterPriceChange_NeverAlterstoredSnapshot()
    {
        var order = Order.Create(Guid.NewGuid(), "Jane Doe", "1 Main St", "Springfield", "62704", "USA");
        var item = order.AddItem(Guid.NewGuid(), "Widget", 9.99m, 2);

        // The snapshot is what the order stored — a later change to the live Product price (not
        // modeled here) should never reach back into this OrderItem or the order's total.
        Assert.Equal(9.99m, item.UnitPriceSnapshot);
        Assert.Equal(19.98m, order.TotalAmount);
    }

    [Fact]
    public void MarkPaid_SetsStatusAndPaymentStatus()
    {
        var order = Order.Create(Guid.NewGuid(), "Jane Doe", "1 Main St", "Springfield", "62704", "USA");
        order.MarkPaid();

        Assert.Equal(OrderStatus.Paid, order.Status);
        Assert.Equal(PaymentStatus.Succeeded, order.PaymentStatus);
    }

    [Fact]
    public void MarkShipped_BeforePaid_Throws()
    {
        var order = Order.Create(Guid.NewGuid(), "Jane Doe", "1 Main St", "Springfield", "62704", "USA");
        Assert.Throws<ShopSphere.Domain.Exceptions.DomainException>(order.MarkShipped);
    }

    [Fact]
    public void Cancel_AfterShipped_Throws()
    {
        var order = Order.Create(Guid.NewGuid(), "Jane Doe", "1 Main St", "Springfield", "62704", "USA");
        order.MarkPaid();
        order.MarkShipped();

        Assert.Throws<ShopSphere.Domain.Exceptions.DomainException>(order.Cancel);
    }
}
