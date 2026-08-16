using ShopSphere.Application.Common;
using ShopSphere.Application.Dtos;
using ShopSphere.Application.Services;
using ShopSphere.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace ShopSphere.Infrastructure.Services;

/// <summary>Injects ShopSphereDbContext directly. Cart prices/stock are always re-read live from Product when rendering the cart — never trusted from a stale client-side cache — and re-validated again at checkout (see OrderService).</summary>
public class CartService(ShopSphereDbContext db) : ICartService
{
    public async Task<CartDto> GetCartAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var cart = await GetOrCreateCartAsync(userId, cancellationToken);
        return await ToCartDtoAsync(cart, cancellationToken);
    }

    public async Task<Result<CartDto>> AddItemAsync(Guid userId, AddCartItemRequest request, CancellationToken cancellationToken = default)
    {
        var product = await db.Products.AsNoTracking().FirstOrDefaultAsync(p => p.Id == request.ProductId && p.IsActive, cancellationToken);
        if (product is null)
        {
            return Result<CartDto>.Failure("Product not found.", ResultErrorType.NotFound);
        }

        var cart = await GetOrCreateCartAsync(userId, cancellationToken);
        var item = cart.AddOrMergeItem(request.ProductId, request.Quantity); // merges into the existing line if the product is already in the cart

        // Cart itself is already tracked (loaded above), so adding a brand-new CartItem to its
        // Items collection does NOT cascade an Added state the way db.Carts.Add(...) on a new
        // root would — with a client-generated (non-default) Guid key, EF's change tracker can't
        // tell "new" from "existing" on its own and defaults to Modified, producing an UPDATE
        // against a row that doesn't exist yet (0 rows affected -> a spurious
        // DbUpdateConcurrencyException). Explicitly Add() any item DetectChanges hasn't seen
        // before; a merged (already-tracked) item is correctly left as Modified.
        if (db.Entry(item).State == EntityState.Detached)
        {
            db.CartItems.Add(item);
        }

        await db.SaveChangesAsync(cancellationToken);

        return Result<CartDto>.Success(await ToCartDtoAsync(cart, cancellationToken));
    }

    public async Task<Result<CartDto>> UpdateItemAsync(Guid userId, Guid productId, UpdateCartItemRequest request, CancellationToken cancellationToken = default)
    {
        var cart = await GetOrCreateCartAsync(userId, cancellationToken);
        var item = cart.Items.FirstOrDefault(i => i.ProductId == productId);
        if (item is null)
        {
            return Result<CartDto>.Failure("Item not found in cart.", ResultErrorType.NotFound);
        }

        item.SetQuantity(request.Quantity);
        await db.SaveChangesAsync(cancellationToken);

        return Result<CartDto>.Success(await ToCartDtoAsync(cart, cancellationToken));
    }

    public async Task<CartDto> RemoveItemAsync(Guid userId, Guid productId, CancellationToken cancellationToken = default)
    {
        var cart = await GetOrCreateCartAsync(userId, cancellationToken);
        cart.RemoveItem(productId);
        await db.SaveChangesAsync(cancellationToken);

        return await ToCartDtoAsync(cart, cancellationToken);
    }

    private async Task<Cart> GetOrCreateCartAsync(Guid userId, CancellationToken cancellationToken)
    {
        var cart = await db.Carts.Include(c => c.Items).FirstOrDefaultAsync(c => c.UserId == userId, cancellationToken);
        if (cart is not null)
        {
            return cart;
        }

        // Registration always creates a cart (see AuthService), but this is a safety net for any
        // account that predates that, or was seeded directly.
        cart = Cart.Create(userId);
        db.Carts.Add(cart);
        await db.SaveChangesAsync(cancellationToken);
        return cart;
    }

    private async Task<CartDto> ToCartDtoAsync(Cart cart, CancellationToken cancellationToken)
    {
        var productIds = cart.Items.Select(i => i.ProductId).ToList();
        var products = await db.Products.AsNoTracking()
            .Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, cancellationToken);

        var items = cart.Items
            .Where(i => products.ContainsKey(i.ProductId))
            .Select(i =>
            {
                var product = products[i.ProductId];
                return new CartItemDto(product.Id, product.Name, product.Price, i.Quantity, product.StockQuantity, product.IsActive);
            })
            .ToList();

        return new CartDto(cart.Id, items, items.Sum(i => i.UnitPrice * i.Quantity));
    }
}
