using ShopSphere.Domain.Common;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace ShopSphere.Infrastructure.Interceptors;

/// <summary>
/// Two responsibilities, both so application/service code never has to remember them by hand:
///   1. Audit stamping — CreatedAtUtc/UpdatedAtUtc/CreatedBy on every IAuditable, set here once
///      instead of in every service method that adds/modifies an entity.
///   2. Soft delete — a hard db.Remove() on an ISoftDeletable entity is rewritten, before it ever
///      reaches SQL, into a flag-set + EntityState.Modified. A global query filter (see the
///      relevant entity configuration) then hides soft-deleted rows by default, so "deleting" a
///      Category/Product never breaks a historical Order's OrderItem snapshot referencing it.
/// </summary>
public class AuditableSaveChangesInterceptor(IHttpContextAccessor httpContextAccessor, TimeProvider timeProvider) : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Apply(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Apply(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void Apply(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        var currentUser = httpContextAccessor.HttpContext?.User?.Identity?.Name;
        var now = timeProvider.GetUtcNow().UtcDateTime;

        // Soft-delete rewrite runs first so a rewritten Deleted->Modified entity is still picked
        // up by the audit loop below (it needs an UpdatedAtUtc stamp too).
        foreach (var entry in context.ChangeTracker.Entries<ISoftDeletable>())
        {
            if (entry.State == EntityState.Deleted)
            {
                entry.State = EntityState.Modified;
                entry.Entity.IsDeleted = true;
                entry.Entity.DeletedAtUtc = now;
            }
        }

        foreach (var entry in context.ChangeTracker.Entries<IAuditable>())
        {
            if (entry.State == EntityState.Added)
            {
                entry.Entity.CreatedAtUtc = now;
                entry.Entity.CreatedBy = currentUser;
            }
            else if (entry.State == EntityState.Modified)
            {
                entry.Entity.UpdatedAtUtc = now;
            }
        }
    }
}
