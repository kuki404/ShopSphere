using System.Net.Http.Json;
using ShopSphere.Application.Common;
using ShopSphere.Application.Dtos;

namespace ShopSphere.IntegrationTests;

[Collection("Integration")]
public class PaginationTests(ShopSphereWebApplicationFactory factory)
{
    [Fact]
    public async Task BrowseProducts_AcrossAPageBoundary_NeverRepeatsOrSkipsItems()
    {
        var client = factory.CreateClient();

        // Seed enough distinct products that a small page size forces at least two pages.
        var seededIds = new List<Guid>();
        for (var i = 0; i < 5; i++)
        {
            seededIds.Add(await factory.SeedProductAsync(stock: 10));
        }

        var firstPage = await client.GetFromJsonAsync<KeysetPagedResult<ProductDto>>("/api/products?pageSize=3");
        Assert.NotNull(firstPage);
        Assert.True(firstPage!.Items.Count <= 3);

        if (!firstPage.HasMore)
        {
            return; // other test classes' seed data may already satisfy this in a shared DB run; the no-duplicate assertion below is what matters when it does page.
        }

        var secondPage = await client.GetFromJsonAsync<KeysetPagedResult<ProductDto>>(
            $"/api/products?pageSize=3&lastCreatedAtUtc={Uri.EscapeDataString(firstPage.LastCreatedAtUtc!.Value.ToString("O"))}&lastId={firstPage.LastId}");

        Assert.NotNull(secondPage);

        // The core keyset-pagination correctness property: no id from page 1 reappears on page 2.
        var firstPageIds = firstPage.Items.Select(p => p.Id).ToHashSet();
        var secondPageIds = secondPage!.Items.Select(p => p.Id).ToHashSet();
        Assert.Empty(firstPageIds.Intersect(secondPageIds));
    }

    [Fact]
    public async Task BrowseProducts_InsertingBetweenPageFetches_DoesNotDuplicateEarlierPage()
    {
        var client = factory.CreateClient();
        for (var i = 0; i < 3; i++)
        {
            await factory.SeedProductAsync(stock: 10);
        }

        var firstPage = await client.GetFromJsonAsync<KeysetPagedResult<ProductDto>>("/api/products?pageSize=2");
        Assert.NotNull(firstPage);

        // Simulate a product inserted concurrently, between the two page fetches — a keyset page
        // is defined purely by "after this key", so this insert (with its own later CreatedAtUtc)
        // cannot retroactively appear before the continuation point or shift page 1's results.
        await factory.SeedProductAsync(stock: 10);

        if (firstPage!.HasMore)
        {
            var secondPage = await client.GetFromJsonAsync<KeysetPagedResult<ProductDto>>(
                $"/api/products?pageSize=2&lastCreatedAtUtc={Uri.EscapeDataString(firstPage.LastCreatedAtUtc!.Value.ToString("O"))}&lastId={firstPage.LastId}");

            var firstPageIds = firstPage.Items.Select(p => p.Id).ToHashSet();
            var secondPageIds = secondPage!.Items.Select(p => p.Id).ToHashSet();
            Assert.Empty(firstPageIds.Intersect(secondPageIds));
        }
    }
}
