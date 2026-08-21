using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ShopSphere.Application.Common;
using ShopSphere.Application.Dtos;

namespace ShopSphere.Web.Services;

/// <summary>Thin typed HttpClient wrapper around ShopSphere.Api. Attaches the access token to every call and transparently refreshes it once on a 401 before giving up.</summary>
public class ShopSphereApiClient(HttpClient http, AuthSession session)
{
    public async Task<(bool Success, string? Error)> RegisterAsync(RegisterRequest request)
    {
        var response = await http.PostAsJsonAsync("api/auth/register", request);
        if (!response.IsSuccessStatusCode)
        {
            return (false, await ReadErrorAsync(response));
        }

        await session.SetAsync((await response.Content.ReadFromJsonAsync<AuthResponse>())!);
        return (true, null);
    }

    public async Task<(bool Success, string? Error)> LoginAsync(LoginRequest request)
    {
        var response = await http.PostAsJsonAsync("api/auth/login", request);
        if (!response.IsSuccessStatusCode)
        {
            return (false, await ReadErrorAsync(response));
        }

        await session.SetAsync((await response.Content.ReadFromJsonAsync<AuthResponse>())!);
        return (true, null);
    }

    public Task LogoutAsync() => session.ClearAsync();

    // --- Catalog (public — no auth required) ---
    public Task<IReadOnlyList<CategoryDto>?> GetCategoriesAsync() =>
        SendAsync<IReadOnlyList<CategoryDto>>(HttpMethod.Get, "api/categories");

    public Task<KeysetPagedResult<ProductDto>?> BrowseProductsAsync(Guid? categoryId, DateTime? lastCreatedAtUtc, Guid? lastId, int pageSize = 12, string? searchTerm = null)
    {
        var query = $"api/products?pageSize={pageSize}";
        if (categoryId is not null) query += $"&categoryId={categoryId}";
        if (!string.IsNullOrWhiteSpace(searchTerm)) query += $"&q={Uri.EscapeDataString(searchTerm.Trim())}";
        if (lastCreatedAtUtc is not null && lastId is not null) query += $"&lastCreatedAtUtc={Uri.EscapeDataString(lastCreatedAtUtc.Value.ToString("O"))}&lastId={lastId}";
        return SendAsync<KeysetPagedResult<ProductDto>>(HttpMethod.Get, query);
    }

    public Task<ProductDto?> GetProductAsync(Guid id) => SendAsync<ProductDto>(HttpMethod.Get, $"api/products/{id}");

    // --- Cart ---
    public Task<CartDto?> GetCartAsync() => SendAsync<CartDto>(HttpMethod.Get, "api/cart");

    public async Task<(CartDto? Cart, string? Error)> AddToCartAsync(AddCartItemRequest request)
    {
        var response = await SendRawAsync(HttpMethod.Post, "api/cart/items", request);
        if (!response.IsSuccessStatusCode)
        {
            return (null, await ReadErrorAsync(response));
        }

        return (await response.Content.ReadFromJsonAsync<CartDto>(), null);
    }

    public Task<CartDto?> UpdateCartItemAsync(Guid productId, UpdateCartItemRequest request) =>
        SendAsync<CartDto>(HttpMethod.Put, $"api/cart/items/{productId}", request);

    public Task<CartDto?> RemoveCartItemAsync(Guid productId) =>
        SendAsync<CartDto>(HttpMethod.Delete, $"api/cart/items/{productId}");

    // --- Orders ---
    public async Task<(OrderDto? Order, string? Error)> CheckoutAsync(CheckoutRequest request)
    {
        var response = await SendRawAsync(HttpMethod.Post, "api/orders/checkout", request);
        if (!response.IsSuccessStatusCode)
        {
            return (null, await ReadErrorAsync(response));
        }

        return (await response.Content.ReadFromJsonAsync<OrderDto>(), null);
    }

    public Task<PagedResult<OrderSummaryDto>?> GetMyOrdersAsync(int page = 1, int pageSize = 20) =>
        SendAsync<PagedResult<OrderSummaryDto>>(HttpMethod.Get, $"api/orders/mine?page={page}&pageSize={pageSize}");

    public Task<OrderDto?> GetOrderAsync(Guid id) => SendAsync<OrderDto>(HttpMethod.Get, $"api/orders/{id}");

    // --- Admin ---
    public Task<PagedResult<ProductDto>?> AdminListProductsAsync(int page = 1, int pageSize = 20) =>
        SendAsync<PagedResult<ProductDto>>(HttpMethod.Get, $"api/products/admin?page={page}&pageSize={pageSize}");

    public Task<ProductDto?> CreateProductAsync(CreateProductRequest request) =>
        SendAsync<ProductDto>(HttpMethod.Post, "api/products", request);

    public async Task<(ProductDto? Product, string? Error)> UpdateProductAsync(Guid id, UpdateProductRequest request)
    {
        var response = await SendRawAsync(HttpMethod.Put, $"api/products/{id}", request);
        if (!response.IsSuccessStatusCode)
        {
            return (null, await ReadErrorAsync(response));
        }

        return (await response.Content.ReadFromJsonAsync<ProductDto>(), null);
    }

    public Task<HttpResponseMessage> DeleteProductAsync(Guid id) => SendRawAsync(HttpMethod.Delete, $"api/products/{id}");

    public async Task<(ProductDto? Product, string? Error)> UpdateStockAsync(Guid id, UpdateStockRequest request)
    {
        var response = await SendRawAsync(HttpMethod.Put, $"api/products/{id}/stock", request);
        if (!response.IsSuccessStatusCode)
        {
            return (null, await ReadErrorAsync(response));
        }

        return (await response.Content.ReadFromJsonAsync<ProductDto>(), null);
    }

    public Task<PagedResult<OrderSummaryDto>?> AdminListOrdersAsync(int page = 1, int pageSize = 20) =>
        SendAsync<PagedResult<OrderSummaryDto>>(HttpMethod.Get, $"api/orders?page={page}&pageSize={pageSize}");

    public async Task<(OrderSummaryDto? Order, string? Error)> ShipOrderAsync(Guid id)
    {
        var response = await SendRawAsync(HttpMethod.Post, $"api/orders/{id}/ship");
        if (!response.IsSuccessStatusCode)
        {
            return (null, await ReadErrorAsync(response));
        }

        return (await response.Content.ReadFromJsonAsync<OrderSummaryDto>(), null);
    }

    public async Task<(OrderSummaryDto? Order, string? Error)> CancelOrderAsync(Guid id)
    {
        var response = await SendRawAsync(HttpMethod.Post, $"api/orders/{id}/cancel");
        if (!response.IsSuccessStatusCode)
        {
            return (null, await ReadErrorAsync(response));
        }

        return (await response.Content.ReadFromJsonAsync<OrderSummaryDto>(), null);
    }

    // --- Categories (admin write; GetCategoriesAsync above is public read) ---
    public async Task<(CategoryDto? Category, string? Error)> CreateCategoryAsync(CreateCategoryRequest request)
    {
        var response = await SendRawAsync(HttpMethod.Post, "api/categories", request);
        if (!response.IsSuccessStatusCode)
        {
            return (null, await ReadErrorAsync(response));
        }

        return (await response.Content.ReadFromJsonAsync<CategoryDto>(), null);
    }

    public async Task<(CategoryDto? Category, string? Error)> UpdateCategoryAsync(Guid id, UpdateCategoryRequest request)
    {
        var response = await SendRawAsync(HttpMethod.Put, $"api/categories/{id}", request);
        if (!response.IsSuccessStatusCode)
        {
            return (null, await ReadErrorAsync(response));
        }

        return (await response.Content.ReadFromJsonAsync<CategoryDto>(), null);
    }

    public async Task<(bool Success, string? Error)> DeleteCategoryAsync(Guid id)
    {
        var response = await SendRawAsync(HttpMethod.Delete, $"api/categories/{id}");
        return response.IsSuccessStatusCode ? (true, null) : (false, await ReadErrorAsync(response));
    }

    /// <summary>Downloads the streamed CSV export as bytes (the bearer token has to be attached server-side by this client — a plain browser link can't carry it), for the Admin Orders page to turn into a file-save via JS interop.</summary>
    public async Task<byte[]?> DownloadOrdersCsvAsync()
    {
        var response = await SendRawAsync(HttpMethod.Get, "api/orders/export");
        return response.IsSuccessStatusCode ? await response.Content.ReadAsByteArrayAsync() : null;
    }

    public string? CurrentAccessToken => session.Current?.AccessToken;

    private async Task<T?> SendAsync<T>(HttpMethod method, string url, object? body = null)
    {
        var response = await SendRawAsync(method, url, body);
        return response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync<T>() : default;
    }

    private async Task<HttpResponseMessage> SendRawAsync(HttpMethod method, string url, object? body = null)
    {
        var response = await SendOnceAsync(method, url, body);

        if (response.StatusCode == HttpStatusCode.Unauthorized && session.Current is not null)
        {
            var refreshed = await TryRefreshAsync();
            if (refreshed)
            {
                response = await SendOnceAsync(method, url, body);
            }
        }

        return response;
    }

    private Task<HttpResponseMessage> SendOnceAsync(HttpMethod method, string url, object? body)
    {
        var request = new HttpRequestMessage(method, url);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        if (session.Current is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", session.Current.AccessToken);
        }

        return http.SendAsync(request);
    }

    private async Task<bool> TryRefreshAsync()
    {
        if (session.Current is null)
        {
            return false;
        }

        var response = await http.PostAsJsonAsync("api/auth/refresh", new RefreshRequest(session.Current.RefreshToken));
        if (!response.IsSuccessStatusCode)
        {
            await session.ClearAsync();
            return false;
        }

        await session.SetAsync((await response.Content.ReadFromJsonAsync<AuthResponse>())!);
        return true;
    }

    private static async Task<string> ReadErrorAsync(HttpResponseMessage response)
    {
        try
        {
            var problem = await response.Content.ReadFromJsonAsync<Dictionary<string, object>>();
            if (problem is not null && problem.TryGetValue("title", out var error))
            {
                return error.ToString() ?? "Request failed.";
            }
        }
        catch
        {
            // Fall through — the body wasn't JSON we recognize.
        }

        return $"Request failed with status {(int)response.StatusCode}.";
    }
}
