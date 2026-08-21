using System.Net.Http.Json;
using Shouldly;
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
    private static Task<KeysetPagedResult<ProductDto>?> BrowseAsync(HttpClient client, string query, CancellationToken ct) =>
        client.GetFromJsonAsync<KeysetPagedResult<ProductDto>>($"/api/products?pageSize=50&q={Uri.EscapeDataString(query)}", ct);

    [Fact]
    public async Task Browse_WithPartialNameMatch_ReturnsOnlyMatchingProducts()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var client = factory.CreateClient();
        var token = $"Zqx{Guid.NewGuid():N}"[..12];
        var matchId = await factory.SeedProductAsync(ct, name: $"Aurora {token} Lamp");
        var otherId = await factory.SeedProductAsync(ct, name: "Unrelated Widget");

        var page = await BrowseAsync(client, token[3..8], ct);

        page.ShouldNotBeNull();
        page!.Items.ShouldContain(p => p.Id == matchId);
        page.Items.ShouldNotContain(p => p.Id == otherId);
    }

    [Fact]
    public async Task Browse_SearchIsCaseInsensitive()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var client = factory.CreateClient();
        var token = $"Kfm{Guid.NewGuid():N}"[..12];
        var matchId = await factory.SeedProductAsync(ct, name: $"Widget {token.ToUpperInvariant()}");

        var page = await BrowseAsync(client, token.ToLowerInvariant(), ct);

        page.ShouldNotBeNull();
        page!.Items.ShouldContain(p => p.Id == matchId);
    }

    [Fact]
    public async Task Browse_SearchMatchesDescriptionAndSku()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var client = factory.CreateClient();
        var token = $"Dsc{Guid.NewGuid():N}"[..12];
        var matchId = await factory.SeedProductAsync(ct, name: "Plain Name", description: $"Contains the marker {token} inside.");

        var byDescription = await BrowseAsync(client, token, ct);
        byDescription.ShouldNotBeNull();
        byDescription!.Items.ShouldContain(p => p.Id == matchId);

        var product = await client.GetFromJsonAsync<ProductDto>($"/api/products/{matchId}", ct);
        product.ShouldNotBeNull();

        var bySku = await BrowseAsync(client, product!.Sku, ct);
        bySku.ShouldNotBeNull();
        bySku!.Items.ShouldContain(p => p.Id == matchId);
    }

    [Fact]
    public async Task Browse_WildcardCharactersInTerm_AreTreatedLiterally()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var client = factory.CreateClient();
        var literalId = await factory.SeedProductAsync(ct, name: $"Discount 50% off {Guid.NewGuid():N}"[..30]);

        // A bare "%" must not behave as a match-everything wildcard: it should only find products
        // whose text really contains a percent sign.
        var page = await BrowseAsync(client, "%", ct);

        page.ShouldNotBeNull();
        page!.Items.ShouldContain(p => p.Id == literalId);
        foreach (var p in page.Items)
        {
            (p.Name.Contains('%') || p.Sku.Contains('%') || p.Description.Contains('%'))
                .ShouldBeTrue($"Unexpected non-matching product '{p.Name}' returned for a literal '%' search.");
        }
    }

    [Fact]
    public async Task Browse_BlankSearchTerm_BehavesLikeNoFilter()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var client = factory.CreateClient();
        await factory.SeedProductAsync(ct);

        var unfiltered = await client.GetFromJsonAsync<KeysetPagedResult<ProductDto>>("/api/products?pageSize=50", ct);
        var blank = await BrowseAsync(client, "   ", ct);

        unfiltered.ShouldNotBeNull();
        blank.ShouldNotBeNull();
        blank!.Items.Select(p => p.Id).ShouldBe(unfiltered!.Items.Select(p => p.Id));
    }
}
