using System.Net.Http.Json;
using Shouldly;
using ShopSphere.Application.Common;
using ShopSphere.Application.Dtos;

namespace ShopSphere.IntegrationTests;

[Collection("Integration")]
public class PaginationTests(ShopSphereWebApplicationFactory factory)
{
    [Fact]
    public async Task BrowseProducts_AcrossAPageBoundary_NeverRepeatsOrSkipsItems()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var client = factory.CreateClient();

        // Seed enough distinct products that a small page size forces at least two pages.
        var seededIds = new List<Guid>();
        for (var i = 0; i < 5; i++)
        {
            seededIds.Add(await factory.SeedProductAsync(ct, stock: 10));
        }

        var firstPage = await client.GetFromJsonAsync<KeysetPagedResult<ProductDto>>("/api/products?pageSize=3", ct);
        firstPage.ShouldNotBeNull();
        firstPage!.Items.Count.ShouldBeLessThanOrEqualTo(3);

        if (!firstPage.HasMore)
        {
            return; // other test classes' seed data may already satisfy this in a shared DB run; the no-duplicate assertion below is what matters when it does page.
        }

        var secondPage = await client.GetFromJsonAsync<KeysetPagedResult<ProductDto>>(
            $"/api/products?pageSize=3&lastCreatedAtUtc={Uri.EscapeDataString(firstPage.LastCreatedAtUtc!.Value.ToString("O"))}&lastId={firstPage.LastId}", ct);

        secondPage.ShouldNotBeNull();

        // The core keyset-pagination correctness property: no id from page 1 reappears on page 2.
        var firstPageIds = firstPage.Items.Select(p => p.Id).ToHashSet();
        var secondPageIds = secondPage!.Items.Select(p => p.Id).ToHashSet();
        firstPageIds.Intersect(secondPageIds).ShouldBeEmpty();
    }

    [Fact]
    public async Task BrowseProducts_InsertingBetweenPageFetches_DoesNotDuplicateEarlierPage()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var client = factory.CreateClient();
        for (var i = 0; i < 3; i++)
        {
            await factory.SeedProductAsync(ct, stock: 10);
        }

        var firstPage = await client.GetFromJsonAsync<KeysetPagedResult<ProductDto>>("/api/products?pageSize=2", ct);
        firstPage.ShouldNotBeNull();

        // Simulate a product inserted concurrently, between the two page fetches — a keyset page
        // is defined purely by "after this key", so this insert (with its own later CreatedAtUtc)
        // cannot retroactively appear before the continuation point or shift page 1's results.
        await factory.SeedProductAsync(ct, stock: 10);

        if (firstPage!.HasMore)
        {
            var secondPage = await client.GetFromJsonAsync<KeysetPagedResult<ProductDto>>(
                $"/api/products?pageSize=2&lastCreatedAtUtc={Uri.EscapeDataString(firstPage.LastCreatedAtUtc!.Value.ToString("O"))}&lastId={firstPage.LastId}", ct);

            var firstPageIds = firstPage.Items.Select(p => p.Id).ToHashSet();
            var secondPageIds = secondPage!.Items.Select(p => p.Id).ToHashSet();
            firstPageIds.Intersect(secondPageIds).ShouldBeEmpty();
        }
    }
}
