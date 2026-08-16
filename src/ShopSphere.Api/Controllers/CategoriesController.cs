using ShopSphere.Api.Authorization;
using ShopSphere.Api.Extensions;
using ShopSphere.Application.Dtos;
using ShopSphere.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ShopSphere.Api.Controllers;

[ApiController]
[Route("api/categories")]
public class CategoriesController(ICatalogService catalogService) : ControllerBase
{
    // Public — the catalog is browsable without login (unlike cart/checkout/order-history).
    [HttpGet]
    [AllowAnonymous]
    public async Task<ActionResult<IReadOnlyList<CategoryDto>>> GetAll(CancellationToken ct) =>
        Ok(await catalogService.GetCategoriesAsync(ct));

    [HttpPost]
    [Authorize(Policy = PolicyNames.AdminOnly)]
    public async Task<ActionResult<CategoryDto>> Create(CreateCategoryRequest request, CancellationToken ct) =>
        (await catalogService.CreateCategoryAsync(request, ct)).ToActionResult(this);

    [HttpPut("{id:guid}")]
    [Authorize(Policy = PolicyNames.AdminOnly)]
    public async Task<ActionResult<CategoryDto>> Update(Guid id, UpdateCategoryRequest request, CancellationToken ct) =>
        (await catalogService.UpdateCategoryAsync(id, request, ct)).ToActionResult(this);

    [HttpDelete("{id:guid}")]
    [Authorize(Policy = PolicyNames.AdminOnly)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct) =>
        (await catalogService.DeleteCategoryAsync(id, ct)).ToActionResult(this);
}
