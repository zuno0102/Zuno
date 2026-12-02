using Microsoft.EntityFrameworkCore;
using Zuno.Rent.Domain.Entities;

namespace Zuno.Rent.Application.Common;

/// <summary>
/// An order's item, found even after the business removed the item from its Rent list.
/// </summary>
/// <remarks>
/// A removed item is kept, marked deleted, and hidden from every read. Reached through
/// <c>order.RentalItem</c>, that hiding also hid the <em>order</em>: the list dropped it while the
/// counts kept it ("All 15" over an empty list), and opening, paying, messaging or moving it failed.
/// The order is still the business's, so its item is read here on its own, deleted or not.
/// </remarks>
internal static class RentalOrderItems
{
    /// <summary>The order with its item filled in; tracked unless <paramref name="track"/> is false.</summary>
    public static async Task<RentalOrder> OrderWithItemAsync(
        this IRentDbContext dbContext, Guid orderId, CancellationToken cancellationToken, bool track = true)
    {
        var orders = track ? dbContext.RentalOrders : dbContext.RentalOrders.AsNoTracking();
        var order = await orders.FirstAsync(o => o.Id == orderId, cancellationToken);

        var items = dbContext.RentalItems.IgnoreQueryFilters();
        order.RentalItem = await (track ? items : items.AsNoTracking())
            .FirstAsync(i => i.Id == order.RentalItemId, cancellationToken);
        return order;
    }

    /// <summary>The names of these items, removed ones included — one read for a whole list.</summary>
    public static async Task<Dictionary<Guid, string>> ItemNamesAsync(
        this IRentDbContext dbContext, IEnumerable<Guid> itemIds, CancellationToken cancellationToken)
    {
        var ids = itemIds.Distinct().ToList();
        return ids.Count == 0
            ? []
            : await dbContext.RentalItems
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(i => ids.Contains(i.Id))
                .ToDictionaryAsync(i => i.Id, i => i.Name, cancellationToken);
    }
}
