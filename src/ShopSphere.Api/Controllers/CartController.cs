using ShopSphere.Api.Extensions;
using ShopSphere.Application.Dtos;
using ShopSphere.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ShopSphere.Api.Controllers;

[ApiController]
[Route("api/cart")]
[Authorize] // login required to add to cart — no anonymous/session carts (kept simple per spec)
public class CartController(ICartService cartService) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<CartDto>> Get(CancellationToken ct) => Ok(await cartService.GetCartAsync(User.GetUserId(), ct));

    [HttpPost("items")]
    public async Task<ActionResult<CartDto>> AddItem(AddCartItemRequest request, CancellationToken ct) =>
        (await cartService.AddItemAsync(User.GetUserId(), request, ct)).ToActionResult(this);

    [HttpPut("items/{productId:guid}")]
    public async Task<ActionResult<CartDto>> UpdateItem(Guid productId, UpdateCartItemRequest request, CancellationToken ct) =>
        (await cartService.UpdateItemAsync(User.GetUserId(), productId, request, ct)).ToActionResult(this);

    [HttpDelete("items/{productId:guid}")]
    public async Task<ActionResult<CartDto>> RemoveItem(Guid productId, CancellationToken ct) =>
        Ok(await cartService.RemoveItemAsync(User.GetUserId(), productId, ct));
}
