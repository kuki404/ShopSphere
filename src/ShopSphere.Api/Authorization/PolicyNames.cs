namespace ShopSphere.Api.Authorization;

public static class PolicyNames
{
    /// <summary>Product/category management + the CSV export — Admin role only.</summary>
    public const string AdminOnly = "AdminOnly";

    /// <summary>A Customer may view/cancel only their OWN order — enforced by OrderOwnerAuthorizationHandler, not by trusting the route/claim alone.</summary>
    public const string OrderOwner = "OrderOwner";
}
