namespace ShopSphere.Domain.Common;

/// <summary>
/// Marker for entities the SaveChangesInterceptor rewrites a hard Remove() into a soft flag-set
/// for. IsDeleted/DeletedAtUtc are never set directly by application code — only by the
/// interceptor — and a global query filter (ShopSphereDbContext) hides soft-deleted rows by default.
/// </summary>
public interface ISoftDeletable
{
    bool IsDeleted { get; set; }
    DateTime? DeletedAtUtc { get; set; }
}

/// <summary>Marker for entities the SaveChangesInterceptor stamps CreatedAtUtc/UpdatedAtUtc/CreatedBy on.</summary>
public interface IAuditable
{
    DateTime CreatedAtUtc { get; set; }
    DateTime? UpdatedAtUtc { get; set; }
    string? CreatedBy { get; set; }
}
