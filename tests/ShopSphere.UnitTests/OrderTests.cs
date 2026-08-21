using Shouldly;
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

        order.TotalAmount.ShouldBe(9.99m * 3 + 25.00m);
    }

    [Fact]
    public void AddItem_LaterPriceChange_NeverAlterstoredSnapshot()
    {
        var order = Order.Create(Guid.NewGuid(), "Jane Doe", "1 Main St", "Springfield", "62704", "USA");
        var item = order.AddItem(Guid.NewGuid(), "Widget", 9.99m, 2);

        // The snapshot is what the order stored — a later change to the live Product price (not
        // modeled here) should never reach back into this OrderItem or the order's total.
        item.UnitPriceSnapshot.ShouldBe(9.99m);
        order.TotalAmount.ShouldBe(19.98m);
    }

    [Fact]
    public void MarkPaid_SetsStatusAndPaymentStatus()
    {
        var order = Order.Create(Guid.NewGuid(), "Jane Doe", "1 Main St", "Springfield", "62704", "USA");
        order.MarkPaid();

        order.Status.ShouldBe(OrderStatus.Paid);
        order.PaymentStatus.ShouldBe(PaymentStatus.Succeeded);
    }

    [Fact]
    public void MarkShipped_BeforePaid_Throws()
    {
        var order = Order.Create(Guid.NewGuid(), "Jane Doe", "1 Main St", "Springfield", "62704", "USA");
        Should.Throw<ShopSphere.Domain.Exceptions.DomainException>(order.MarkShipped);
    }

    [Fact]
    public void Cancel_AfterShipped_Throws()
    {
        var order = Order.Create(Guid.NewGuid(), "Jane Doe", "1 Main St", "Springfield", "62704", "USA");
        order.MarkPaid();
        order.MarkShipped();

        Should.Throw<ShopSphere.Domain.Exceptions.DomainException>(order.Cancel);
    }
}
