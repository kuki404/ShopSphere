using Microsoft.Extensions.Time.Testing;
using Shouldly;
using ShopSphere.Domain.Entities;

namespace ShopSphere.UnitTests;

/// <summary>
/// Before TimeProvider, RefreshToken.Create/Revoke/IsActive stamped wall-clock DateTime.UtcNow
/// directly — an expiry boundary like "exactly at ExpiresAtUtc" or "the instant after" was not
/// something a test could hit precisely; you could only assert "roughly now" with a tolerance.
/// FakeTimeProvider lets us drive the clock to the exact boundary and assert the real transition.
/// </summary>
public class RefreshTokenTests
{
    [Fact]
    public void IsActiveAt_TransitionsToFalse_ExactlyAtExpiryInstant()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.Parse("2026-01-01T00:00:00Z"));
        var token = RefreshToken.Create(Guid.NewGuid(), "hash", TimeSpan.FromMinutes(30), clock);

        // One tick before expiry: still active.
        clock.SetUtcNow(new DateTimeOffset(token.ExpiresAtUtc.AddTicks(-1), TimeSpan.Zero));
        token.IsActiveAt(clock).ShouldBeTrue();

        // Advance the fake clock to the EXACT expiry instant — previously (real DateTime.UtcNow)
        // this boundary could only be approximated with a sleep/tolerance; here it's deterministic.
        clock.SetUtcNow(new DateTimeOffset(token.ExpiresAtUtc, TimeSpan.Zero));
        token.IsActiveAt(clock).ShouldBeFalse();
    }

    [Fact]
    public void Revoke_StampsRevokedAtUtc_FromControlledClock()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.Parse("2026-01-01T00:00:00Z"));
        var token = RefreshToken.Create(Guid.NewGuid(), "hash", TimeSpan.FromDays(30), clock);

        clock.Advance(TimeSpan.FromDays(5));
        var replacementId = Guid.NewGuid();
        token.Revoke(replacementId, clock);

        token.RevokedAtUtc.ShouldBe(clock.GetUtcNow().UtcDateTime);
        token.ReplacedByTokenId.ShouldBe(replacementId);
        // Expiry was computed from the ORIGINAL clock reading (Create time), not the later Revoke
        // time — proves the two clock reads are independent and the fake clock didn't leak state.
        token.ExpiresAtUtc.ShouldBe(DateTimeOffset.Parse("2026-01-31T00:00:00Z").UtcDateTime);
    }
}
