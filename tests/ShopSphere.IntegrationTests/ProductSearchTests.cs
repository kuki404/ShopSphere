using System.Net.Http.Json;
using ShopSphere.Application.Common;
using ShopSphere.Application.Dtos;

namespace ShopSphere.IntegrationTests;

/// <summary>
/// Covers the public browse endpoint's ?q= filter. These run against real SQL Server, so they
/// also prove the LIKE predicate actually translates to SQL — a client-evaluated Contains would
/// throw at query time rather than silently pass.
/// </summary>
[Collection("Integration")]
public class ProductSearchTests(ShopSphereWebApplicationFactory factory)
{
    private static Task<KeysetPagedResult<ProductDto>?> BrowseAsync(HttpClient client, string query) =>
        client.GetFromJsonAsync<KeysetPagedResult<ProductDto>>($"/api/products?pageSize=50&q={Uri.EscapeDataString(query)}");

    [Fact]
    public async Task Browse_WithPartialNameMatch_ReturnsOnlyMatchingProducts()
    {
        var client = factory.CreateClient();
        var token = $"Zqx{Guid.NewGuid():N}"[..12];
        var matchId = await factory.SeedProductAsync(name: $"Aurora {token} Lamp");
        var otherId = await factory.SeedProductAsync(name: "Unrelated Widget");

        var page = await BrowseAsync(client, token[3..8]);

        Assert.NotNull(page);
        Assert.Contains(page!.Items, p => p.Id == matchId);
        Assert.DoesNotContain(page.Items, p => p.Id == otherId);
    }

    [Fact]
    public async Task Browse_SearchIsCaseInsensitive()
    {
        var client = factory.CreateClient();
        var token = $"Kfm{Guid.NewGuid():N}"[..12];
        var matchId = await factory.SeedProductAsync(name: $"Widget {token.ToUpperInvariant()}");

        var page = await BrowseAsync(client, token.ToLowerInvariant());

        Assert.NotNull(page);
        Assert.Contains(page!.Items, p => p.Id == matchId);
    }

    [Fact]
    public async Task Browse_SearchMatchesDescriptionAndSku()
    {
        var client = factory.CreateClient();
        var token = $"Dsc{Guid.NewGuid():N}"[..12];
        var matchId = await factory.SeedProductAsync(name: "Plain Name", description: $"Contains the marker {token} inside.");

        var byDescription = await BrowseAsync(client, token);
        Assert.NotNull(byDescription);
        Assert.Contains(byDescription!.Items, p => p.Id == matchId);

        var product = await client.GetFromJsonAsync<ProductDto>($"/api/products/{matchId}");
        Assert.NotNull(product);

        var bySku = await BrowseAsync(client, product!.Sku);
        Assert.NotNull(bySku);
        Assert.Contains(bySku!.Items, p => p.Id == matchId);
    }

    [Fact]
    public async Task Browse_WildcardCharactersInTerm_AreTreatedLiterally()
    {
        var client = factory.CreateClient();
        var literalId = await factory.SeedProductAsync(name: $"Discount 50% off {Guid.NewGuid():N}"[..30]);

        // A bare "%" must not behave as a match-everything wildcard: it should only find products
        // whose text really contains a percent sign.
        var page = await BrowseAsync(client, "%");

        Assert.NotNull(page);
        Assert.Contains(page!.Items, p => p.Id == literalId);
        Assert.All(page.Items, p => Assert.True(
            p.Name.Contains('%') || p.Sku.Contains('%') || p.Description.Contains('%'),
            $"Unexpected non-matching product '{p.Name}' returned for a literal '%' search."));
    }

    [Fact]
    public async Task Browse_BlankSearchTerm_BehavesLikeNoFilter()
    {
        var client = factory.CreateClient();
        await factory.SeedProductAsync();

        var unfiltered = await client.GetFromJsonAsync<KeysetPagedResult<ProductDto>>("/api/products?pageSize=50");
        var blank = await BrowseAsync(client, "   ");

        Assert.NotNull(unfiltered);
        Assert.NotNull(blank);
        Assert.Equal(unfiltered!.Items.Select(p => p.Id), blank!.Items.Select(p => p.Id));
    }
}
