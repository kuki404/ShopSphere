using ShopSphere.Application.Common;
using ShopSphere.Application.Dtos;

namespace ShopSphere.Application.Services;

public interface IOrderService
{
    Task<Result<OrderDto>> CheckoutAsync(Guid userId, CheckoutRequest request, CancellationToken cancellationToken = default);
    Task<PagedResult<OrderSummaryDto>> GetMyOrdersAsync(Guid userId, PagedRequest paging, CancellationToken cancellationToken = default);

    /// <summary>Ownership is enforced by the caller (OrderOwnerAuthorizationHandler) before this returns data — see OrdersController.</summary>
    Task<Result<OrderDto>> GetOrderByIdAsync(Guid orderId, CancellationToken cancellationToken = default);
    Task<Guid?> GetOwnerUserIdAsync(Guid orderId, CancellationToken cancellationToken = default);

    Task<PagedResult<OrderSummaryDto>> AdminListOrdersAsync(PagedRequest paging, CancellationToken cancellationToken = default);

    /// <summary>Streams every order as a CSV row directly to the response writer as rows are read from the database — never materializes the full result set into memory first.</summary>
    IAsyncEnumerable<OrderDto> StreamAllOrdersAsync(CancellationToken cancellationToken = default);

    /// <summary>Admin fulfilment action. Fails (Validation) if the order isn't Paid — Order.MarkShipped enforces that invariant.</summary>
    Task<Result<OrderSummaryDto>> MarkOrderShippedAsync(Guid orderId, CancellationToken cancellationToken = default);

    /// <summary>Admin fulfilment action. Fails (Validation) if the order is already Shipped — Order.Cancel enforces that invariant.</summary>
    Task<Result<OrderSummaryDto>> CancelOrderAsync(Guid orderId, CancellationToken cancellationToken = default);
}
