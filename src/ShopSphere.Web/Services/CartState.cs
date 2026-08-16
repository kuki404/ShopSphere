using ShopSphere.Application.Dtos;

namespace ShopSphere.Web.Services;

/// <summary>Scoped, circuit-lifetime cache of the item count shown in the nav's cart badge — refreshed after any cart mutation so the badge never needs its own polling loop.</summary>
public class CartState(ShopSphereApiClient apiClient)
{
    public int ItemCount { get; private set; }

    public event Action? Changed;

    public async Task RefreshAsync()
    {
        var cart = await apiClient.GetCartAsync();
        ItemCount = cart?.Items.Sum(i => i.Quantity) ?? 0;
        Changed?.Invoke();
    }
}
