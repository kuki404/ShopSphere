using ShopSphere.Application.Common;
using ShopSphere.Application.Dtos;

namespace ShopSphere.Application.Services;

public interface ICartService
{
    Task<CartDto> GetCartAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<Result<CartDto>> AddItemAsync(Guid userId, AddCartItemRequest request, CancellationToken cancellationToken = default);
    Task<Result<CartDto>> UpdateItemAsync(Guid userId, Guid productId, UpdateCartItemRequest request, CancellationToken cancellationToken = default);
    Task<CartDto> RemoveItemAsync(Guid userId, Guid productId, CancellationToken cancellationToken = default);
}
