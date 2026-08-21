using ShopSphere.Application.Common;
using ShopSphere.Application.Dtos;
using ShopSphere.Application.Mapping;
using ShopSphere.Application.Services;
using ShopSphere.Domain.Entities;
using ShopSphere.Domain.Exceptions;
using ShopSphere.Infrastructure.Query;
using Microsoft.EntityFrameworkCore;

namespace ShopSphere.Infrastructure.Services;

/// <summary>Injects ShopSphereDbContext directly — no repository layer.</summary>
public class OrderService(ShopSphereDbContext db, TimeProvider timeProvider) : IOrderService
{
    /// <summary>
    /// The one genuinely transactional write in this app. In a single database transaction:
    ///   1. Re-validates the cart against LIVE product stock/active flags (never trusts anything
    ///      cached on the cart — a product could have sold out or been delisted since it was added).
    ///   2. Decrements Product.StockQuantity per line, guarded by Product.RowVersion — if a
    ///      concurrent checkout already consumed the stock between our read and our write, EF
    ///      Core's optimistic concurrency check throws DbUpdateConcurrencyException instead of
    ///      silently taking stock negative, and we surface that as a clear conflict.
    ///   3. Creates the Order + OrderItem rows with name/price SNAPSHOTS (never a live join back
    ///      to Product), so a later price change never retroactively alters this receipt.
    ///   4. Clears the cart.
    /// EnableRetryOnFailure() requires manual transactions to go through the execution strategy so
    /// a transient-fault retry replays the whole unit instead of resuming a half-open transaction.
    /// </summary>
    public async Task<Result<OrderDto>> CheckoutAsync(Guid userId, CheckoutRequest request, CancellationToken cancellationToken = default)
    {
        var cart = await db.Carts.Include(c => c.Items).FirstOrDefaultAsync(c => c.UserId == userId, cancellationToken);
        if (cart is null || cart.Items.Count == 0)
        {
            return Result<OrderDto>.Failure("Your cart is empty.");
        }

        var strategy = db.Database.CreateExecutionStrategy();

        return await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

            var productIds = cart.Items.Select(i => i.ProductId).ToList();
            var products = await db.Products.Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, cancellationToken);

            // Re-validate live stock/active state before touching anything — never trust the cart.
            var conflicts = new List<string>();
            foreach (var item in cart.Items)
            {
                if (!products.TryGetValue(item.ProductId, out var product) || !product.IsActive)
                {
                    conflicts.Add($"'{item.ProductId}' is no longer available.");
                    continue;
                }

                if (product.StockQuantity < item.Quantity)
                {
                    conflicts.Add($"'{product.Name}': only {product.StockQuantity} left (requested {item.Quantity}).");
                }
            }

            if (conflicts.Count > 0)
            {
                await transaction.RollbackAsync(cancellationToken);
                return Result<OrderDto>.Failure("Some items are out of stock, please review your cart: " + string.Join(" ", conflicts), ResultErrorType.Conflict);
            }

            var order = Order.Create(userId, request.ShippingName, request.ShippingAddressLine, request.ShippingCity, request.ShippingPostalCode, request.ShippingCountry, timeProvider);

            foreach (var item in cart.Items)
            {
                var product = products[item.ProductId];
                product.DecrementStock(item.Quantity); // RowVersion is the concurrency guard applied at SaveChanges below
                order.AddItem(product.Id, product.Name, product.Price, item.Quantity);
            }

            order.MarkPaid(); // simulated payment — no real gateway, succeeds synchronously for the demo
            db.Orders.Add(order);
            cart.Clear();

            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                // Someone else's checkout committed a stock decrement for one of these products
                // between our read above and this SaveChanges — never a corrupted/negative count,
                // just a clean "try again" for the loser of the race.
                await transaction.RollbackAsync(cancellationToken);
                return Result<OrderDto>.Failure("Some items are out of stock, please review your cart and try again.", ResultErrorType.Conflict);
            }

            await transaction.CommitAsync(cancellationToken);

            var dto = await db.Orders.AsNoTracking().Where(o => o.Id == order.Id).Select(OrderProjections.ToOrderDto).FirstAsync(cancellationToken);
            return Result<OrderDto>.Success(dto);
        });
    }

    public Task<PagedResult<OrderSummaryDto>> GetMyOrdersAsync(Guid userId, PagedRequest paging, CancellationToken cancellationToken = default) =>
        db.Orders.AsNoTracking().Where(o => o.UserId == userId).OrderByDescending(o => o.CreatedAtUtc)
            .ToPagedResultAsync(OrderProjections.ToOrderSummaryDto, paging, cancellationToken);

    public async Task<Result<OrderDto>> GetOrderByIdAsync(Guid orderId, CancellationToken cancellationToken = default)
    {
        var dto = await db.Orders.AsNoTracking().Where(o => o.Id == orderId).Select(OrderProjections.ToOrderDto).FirstOrDefaultAsync(cancellationToken);
        return dto is null ? Result<OrderDto>.Failure("Order not found.", ResultErrorType.NotFound) : Result<OrderDto>.Success(dto);
    }

    public Task<Guid?> GetOwnerUserIdAsync(Guid orderId, CancellationToken cancellationToken = default) =>
        db.Orders.AsNoTracking().Where(o => o.Id == orderId).Select(o => (Guid?)o.UserId).FirstOrDefaultAsync(cancellationToken);

    public Task<PagedResult<OrderSummaryDto>> AdminListOrdersAsync(PagedRequest paging, CancellationToken cancellationToken = default) =>
        db.Orders.AsNoTracking().OrderByDescending(o => o.CreatedAtUtc).ToPagedResultAsync(OrderProjections.ToOrderSummaryDto, paging, cancellationToken);

    /// <summary>
    /// IAsyncEnumerable straight off the DbContext's own streaming query — EF Core yields each row
    /// as SQL Server sends it, and the controller writes each CSV line as it arrives (see
    /// OrdersController.ExportCsv). Nothing here ever materializes into a List&lt;OrderDto&gt;
    /// first: a large order history is written to the response one row at a time instead of being
    /// held entirely in server memory before the first byte goes out.
    /// </summary>
    public IAsyncEnumerable<OrderDto> StreamAllOrdersAsync(CancellationToken cancellationToken = default) =>
        db.Orders.AsNoTracking().OrderBy(o => o.CreatedAtUtc).Select(OrderProjections.ToOrderDto).AsAsyncEnumerable();

    public Task<Result<OrderSummaryDto>> MarkOrderShippedAsync(Guid orderId, CancellationToken cancellationToken = default) =>
        TransitionAsync(orderId, order => order.MarkShipped(), cancellationToken);

    public Task<Result<OrderSummaryDto>> CancelOrderAsync(Guid orderId, CancellationToken cancellationToken = default) =>
        TransitionAsync(orderId, order => order.Cancel(), cancellationToken);

    /// <summary>Shared plumbing for the admin fulfilment actions — loads the order, applies the domain transition, and turns the DomainException the entity throws for an invalid transition into a Result.Failure instead of a 500.</summary>
    private async Task<Result<OrderSummaryDto>> TransitionAsync(Guid orderId, Action<Order> transition, CancellationToken cancellationToken)
    {
        var order = await db.Orders.FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);
        if (order is null)
        {
            return Result<OrderSummaryDto>.Failure("Order not found.", ResultErrorType.NotFound);
        }

        try
        {
            transition(order);
        }
        catch (DomainException ex)
        {
            return Result<OrderSummaryDto>.Failure(ex.Message);
        }

        await db.SaveChangesAsync(cancellationToken);
        return Result<OrderSummaryDto>.Success(new OrderSummaryDto(order.Id, order.OrderNumber, order.Status, order.PaymentStatus, order.TotalAmount, order.CreatedAtUtc));
    }
}
