using ShopSphere.Application.Common;
using ShopSphere.Application.Dtos;

namespace ShopSphere.Application.Services;

public interface IAuthService
{
    Task<Result<AuthResponse>> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default);
    Task<Result<AuthResponse>> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default);
    Task<Result<AuthResponse>> RefreshAsync(string rawRefreshToken, CancellationToken cancellationToken = default);
    Task RevokeAsync(string rawRefreshToken, CancellationToken cancellationToken = default);
}
