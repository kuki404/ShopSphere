using System.Globalization;
using System.Text;
using ShopSphere.Api.Authorization;
using ShopSphere.Api.Extensions;
using ShopSphere.Application.Common;
using ShopSphere.Application.Dtos;
using ShopSphere.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ShopSphere.Api.Controllers;

[ApiController]
[Route("api/orders")]
[Authorize]
public class OrdersController(IOrderService orderService, IAuthorizationService authorizationService) : ControllerBase
{
    [HttpPost("checkout")]
    public async Task<ActionResult<OrderDto>> Checkout(CheckoutRequest request, CancellationToken ct) =>
        (await orderService.CheckoutAsync(User.GetUserId(), request, ct)).ToActionResult(this);

    [HttpGet("mine")]
    public async Task<ActionResult<PagedResult<OrderSummaryDto>>> GetMine([FromQuery] PagedRequest paging, CancellationToken ct) =>
        Ok(await orderService.GetMyOrdersAsync(User.GetUserId(), paging, ct));

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<OrderDto>> GetById(Guid id, CancellationToken ct)
    {
        // Resource-based authorization: look up who actually owns this order BEFORE deciding
        // whether to return it — a Customer requesting another user's order id gets the same 404
        // as a nonexistent id (never a 403 that would confirm the id is valid but "not yours",
        // which would itself leak information via response-shape).
        var ownerUserId = await orderService.GetOwnerUserIdAsync(id, ct);
        if (ownerUserId is null)
        {
            return NotFound();
        }

        var authResult = await authorizationService.AuthorizeAsync(
            User, new OrderOwnershipResource(id, ownerUserId.Value), new SameOwnerOrAdminRequirement());
        if (!authResult.Succeeded)
        {
            return NotFound();
        }

        return (await orderService.GetOrderByIdAsync(id, ct)).ToActionResult(this);
    }

    [HttpGet]
    [Authorize(Policy = PolicyNames.AdminOnly)]
    public async Task<ActionResult<PagedResult<OrderSummaryDto>>> GetAll([FromQuery] PagedRequest paging, CancellationToken ct) =>
        Ok(await orderService.AdminListOrdersAsync(paging, ct));

    /// <summary>
    /// Streams every order as a CSV row directly to the response body as it's read from the
    /// database — Response.BodyWriter is flushed per row via the StreamWriter, so a large order
    /// history never has to be held entirely as a List&lt;OrderDto&gt; in server memory before the
    /// first byte reaches the client. Admin-only: this is a full data export.
    /// </summary>
    [HttpGet("export")]
    [Authorize(Policy = PolicyNames.AdminOnly)]
    public async Task ExportCsv(CancellationToken ct)
    {
        Response.ContentType = "text/csv";
        Response.Headers.ContentDisposition = $"attachment; filename=\"orders-{DateTime.UtcNow:yyyyMMdd-HHmmss}.csv\"";

        await using var writer = new StreamWriter(Response.Body, Encoding.UTF8, leaveOpen: true);
        await writer.WriteLineAsync("OrderNumber,Status,PaymentStatus,TotalAmount,CreatedAtUtc,ShippingName,ShippingCity,ShippingCountry,ItemCount");

        await foreach (var order in orderService.StreamAllOrdersAsync(ct).WithCancellation(ct))
        {
            var line = string.Join(',',
                CsvEscape(order.OrderNumber),
                order.Status,
                order.PaymentStatus,
                order.TotalAmount.ToString(CultureInfo.InvariantCulture),
                order.CreatedAtUtc.ToString("O"),
                CsvEscape(order.ShippingName),
                CsvEscape(order.ShippingCity),
                CsvEscape(order.ShippingCountry),
                order.Items.Count);

            await writer.WriteLineAsync(line);
            await writer.FlushAsync(ct); // push this row to the client now, not after the loop ends
        }
    }

    [HttpPost("{id:guid}/ship")]
    [Authorize(Policy = PolicyNames.AdminOnly)]
    public async Task<ActionResult<OrderSummaryDto>> Ship(Guid id, CancellationToken ct) =>
        (await orderService.MarkOrderShippedAsync(id, ct)).ToActionResult(this);

    [HttpPost("{id:guid}/cancel")]
    [Authorize(Policy = PolicyNames.AdminOnly)]
    public async Task<ActionResult<OrderSummaryDto>> Cancel(Guid id, CancellationToken ct) =>
        (await orderService.CancelOrderAsync(id, ct)).ToActionResult(this);

    private static string CsvEscape(string value) =>
        value.Contains(',') || value.Contains('"') ? $"\"{value.Replace("\"", "\"\"")}\"" : value;
}
