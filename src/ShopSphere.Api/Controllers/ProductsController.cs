using ShopSphere.Api.Authorization;
using ShopSphere.Api.Extensions;
using ShopSphere.Application.Common;
using ShopSphere.Application.Dtos;
using ShopSphere.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ShopSphere.Api.Controllers;

[ApiController]
[Route("api/products")]
public class ProductsController(ICatalogService catalogService) : ControllerBase
{
    /// <summary>Public catalog browse — keyset-paginated (see KeysetPagedRequest), active products only. <paramref name="q"/> is an optional free-text filter over name, SKU and description.</summary>
    [HttpGet]
    [AllowAnonymous]
    public async Task<ActionResult<KeysetPagedResult<ProductDto>>> Browse([FromQuery] Guid? categoryId, [FromQuery] string? q, [FromQuery] KeysetPagedRequest paging, CancellationToken ct) =>
        Ok(await catalogService.BrowseProductsAsync(categoryId, q, paging, ct));

    [HttpGet("{id:guid}")]
    [AllowAnonymous]
    public async Task<ActionResult<ProductDto>> GetById(Guid id, CancellationToken ct) =>
        (await catalogService.GetProductByIdAsync(id, ct)).ToActionResult(this);

    /// <summary>Admin listing — offset-paginated, includes inactive products (the public Browse endpoint above never does).</summary>
    [HttpGet("admin")]
    [Authorize(Policy = PolicyNames.AdminOnly)]
    public async Task<ActionResult<PagedResult<ProductDto>>> AdminList([FromQuery] PagedRequest paging, CancellationToken ct) =>
        Ok(await catalogService.AdminListProductsAsync(paging, ct));

    [HttpPost]
    [Authorize(Policy = PolicyNames.AdminOnly)]
    public async Task<ActionResult<ProductDto>> Create(CreateProductRequest request, CancellationToken ct) =>
        (await catalogService.CreateProductAsync(request, ct)).ToActionResult(this);

    [HttpPut("{id:guid}")]
    [Authorize(Policy = PolicyNames.AdminOnly)]
    public async Task<ActionResult<ProductDto>> Update(Guid id, UpdateProductRequest request, CancellationToken ct) =>
        (await catalogService.UpdateProductAsync(id, request, ct)).ToActionResult(this);

    [HttpPut("{id:guid}/stock")]
    [Authorize(Policy = PolicyNames.AdminOnly)]
    public async Task<ActionResult<ProductDto>> UpdateStock(Guid id, UpdateStockRequest request, CancellationToken ct) =>
        (await catalogService.UpdateStockAsync(id, request, ct)).ToActionResult(this);

    [HttpDelete("{id:guid}")]
    [Authorize(Policy = PolicyNames.AdminOnly)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct) =>
        (await catalogService.DeleteProductAsync(id, ct)).ToActionResult(this);
}
