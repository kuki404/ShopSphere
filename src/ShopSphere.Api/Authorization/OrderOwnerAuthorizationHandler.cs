using ShopSphere.Infrastructure.Identity;
using Microsoft.AspNetCore.Authorization;

namespace ShopSphere.Api.Authorization;

public class SameOwnerOrAdminRequirement : IAuthorizationRequirement;

/// <summary>Resource passed to the handler — deliberately not the client-facing OrderDto (which never exposes UserId), just enough to authorize against.</summary>
public record OrderOwnershipResource(Guid OrderId, Guid OwnerUserId);

/// <summary>
/// Resource-based authorization: an order can be viewed/cancelled by the customer who placed it,
/// or by an Admin — checked against the order's ACTUAL owner (looked up server-side by
/// OrdersController before this runs), not just the caller's role or the id in the route. This is
/// what stops "customer A views customer B's order by guessing its id" even though both hold the
/// Customer role and both present a valid token.
/// </summary>
public class OrderOwnerAuthorizationHandler : AuthorizationHandler<SameOwnerOrAdminRequirement, OrderOwnershipResource>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        SameOwnerOrAdminRequirement requirement,
        OrderOwnershipResource resource)
    {
        if (context.User.IsInRole(Roles.Admin))
        {
            context.Succeed(requirement);
            return Task.CompletedTask;
        }

        var userIdClaim = context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
            ?? context.User.FindFirst("sub")?.Value;

        if (Guid.TryParse(userIdClaim, out var userId) && userId == resource.OwnerUserId)
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
