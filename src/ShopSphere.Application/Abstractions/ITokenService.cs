namespace ShopSphere.Application.Abstractions;

public record TokenSubject(Guid UserId, string Email, string DisplayName, bool IsAdmin);

public record AccessToken(string Value, DateTime ExpiresAtUtc);

public interface ITokenService
{
    AccessToken CreateAccessToken(TokenSubject subject);
    (string RawToken, string TokenHash) CreateRefreshToken();
    string HashRefreshToken(string rawToken);
}
