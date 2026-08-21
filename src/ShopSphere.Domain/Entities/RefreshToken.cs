namespace ShopSphere.Domain.Entities;

/// <summary>Rotation + reuse-detection state for a single refresh token (see AuthController.Refresh).</summary>
public class RefreshToken
{
    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public string TokenHash { get; private set; } = string.Empty;
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime ExpiresAtUtc { get; private set; }
    public DateTime? RevokedAtUtc { get; private set; }
    public Guid? ReplacedByTokenId { get; private set; }

    public bool IsActive => IsActiveAt(TimeProvider.System);

    /// <summary>TimeProvider-aware form of <see cref="IsActive"/> so callers (and tests) can drive the "is this token still active" check off a controlled clock instead of the real one.</summary>
    public bool IsActiveAt(TimeProvider timeProvider) => RevokedAtUtc is null && timeProvider.GetUtcNow().UtcDateTime < ExpiresAtUtc;

    private RefreshToken()
    {
        // EF Core materialization constructor.
    }

    /// <param name="timeProvider">Defaults to the real system clock when omitted; AuthService passes its injected TimeProvider.</param>
    public static RefreshToken Create(Guid userId, string tokenHash, TimeSpan lifetime, TimeProvider? timeProvider = null)
    {
        var now = (timeProvider ?? TimeProvider.System).GetUtcNow().UtcDateTime;
        return new()
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            TokenHash = tokenHash,
            CreatedAtUtc = now,
            ExpiresAtUtc = now.Add(lifetime)
        };
    }

    public void Revoke(Guid? replacedByTokenId = null, TimeProvider? timeProvider = null)
    {
        RevokedAtUtc = (timeProvider ?? TimeProvider.System).GetUtcNow().UtcDateTime;
        ReplacedByTokenId = replacedByTokenId;
    }
}
