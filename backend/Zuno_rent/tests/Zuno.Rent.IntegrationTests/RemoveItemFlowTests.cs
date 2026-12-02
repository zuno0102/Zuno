using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;

namespace Zuno.Rent.IntegrationTests;

/// <summary>
/// A business removing a rent item through real Postgres: it goes, and stays out of its list — also
/// when the item has cancellation steps, kept in its JSON column (removing one of those once failed).
/// </summary>
public class RemoveItemFlowTests(RentApiFactory factory) : IClassFixture<RentApiFactory>
{
    private static async Task<JsonElement> Data(HttpResponseMessage response)
    {
        response.IsSuccessStatusCode.Should().BeTrue(await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
    }

    [Fact]
    public async Task An_item_with_cancellation_steps_is_removed_and_gone_from_the_list()
    {
        var owner = factory.ClientFor(Guid.NewGuid());
        var item = await Data(await owner.PostAsJsonAsync("/api/v1/business/rentals", new
        {
            rentalCategoryId = "b2222222-0000-0000-0000-000000000001",
            name = "Wall decoration",
            priceType = "Daily",
            price = 800,
            quantityOwned = 2,
            districtIds = new[] { "106ed900-3319-e16c-796b-a3a11ea1a1e9" },
            cancelSteps = new[] { new { unitsBefore = 0, percent = 5 }, new { unitsBefore = 3, percent = 2 } },
        }));
        var id = item.GetProperty("id").GetString();

        var removed = await owner.DeleteAsync($"/api/v1/business/rentals/{id}");

        removed.StatusCode.Should().Be(HttpStatusCode.NoContent, await removed.Content.ReadAsStringAsync());
        // Gone from the business's own list (there is no page for one item to ask for).
        var list = await owner.GetAsync("/api/v1/business/rentals");
        list.StatusCode.Should().Be(HttpStatusCode.OK);
        (await list.Content.ReadAsStringAsync()).Should().NotContain(id!);
    }
}
