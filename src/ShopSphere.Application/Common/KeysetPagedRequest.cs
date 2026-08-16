using System.ComponentModel.DataAnnotations;

namespace ShopSphere.Application.Common;

/// <summary>
/// Continuation-token pagination for the product catalog. Unlike PagedRequest's OFFSET/skip,
/// keyset pagination asks "give me rows after this point in a stable order" — it never pays the
/// cost of the database walking and discarding `Skip` rows, and results stay stable even as
/// products are inserted concurrently (an OFFSET page can duplicate or skip rows when the
/// underlying set changes between page fetches; a keyset page cannot, because "after this key"
/// is unaffected by inserts elsewhere in the set).
/// </summary>
public record KeysetPagedRequest(
    DateTime? LastCreatedAtUtc = null,
    Guid? LastId = null,
    [Range(1, KeysetPagedRequest.MaxPageSize)] int PageSize = 20)
{
    public const int MaxPageSize = 100;
}

/// <summary>HasMore + the last item's composite key let the client request the next page without a second round-trip to discover it.</summary>
public record KeysetPagedResult<T>(IReadOnlyList<T> Items, bool HasMore, DateTime? LastCreatedAtUtc, Guid? LastId);
