using FluentAssertions;
using Zuno.Rent.Application.Orders;

namespace Zuno.Rent.UnitTests;

/// <summary>
/// The status chips say which statuses wait on the business, so the app badges only those:
/// a new booking to send out, a rent to bring back, an unpaid booking to watch, money to give back.
/// Returned and cancelled orders are done and never count.
/// </summary>
public class OrderCountsBusinessActsTests : IDisposable
{
    private readonly TestRent _rent = new();

    public void Dispose() => _rent.Dispose();

    [Fact]
    public async Task Only_statuses_with_a_business_step_are_marked()
    {
        _rent.As(TestRent.OwnerA);

        var counts = await new RentalOrderQueryHandlers(_rent.User, _rent.Db, _rent.Settings)
            .Handle(new GetRentalOrderCountsQuery(), default);

        counts.ToDictionary(c => c.Status, c => c.BusinessActs).Should().BeEquivalentTo(new Dictionary<string, bool>
        {
            ["RefundDue"] = true,
            ["Booked"] = true,
            ["OnRent"] = true,
            ["AwaitingAdvance"] = true,
            ["Returned"] = false,
            ["Cancelled"] = false,
        });
    }
}
