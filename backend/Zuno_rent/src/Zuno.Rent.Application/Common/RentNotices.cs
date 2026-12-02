using System.Globalization;
using Zuno.Rent.Domain.Entities;
using Zuno.Rent.Domain.Enums;

namespace Zuno.Rent.Application.Common;

/// <summary>
/// Tells somebody about a rent order through Zuno's one bell, which lives in the Service API.
/// </summary>
/// <remarks>
/// Handing a notice over never fails and never waits: it is queued and sent in the background, so a
/// booking or a step on an order is never held up, or refused, because the bell is unreachable.
/// </remarks>
public interface IAreaNotifier
{
    void Notify(AreaNotice notice);
}

/// <summary>
/// One notification, in the Service API's own words: <see cref="Kind"/> and <see cref="Target"/> are
/// the names of its <c>NotificationKind</c> and <c>NotificationTarget</c> values.
/// </summary>
public record AreaNotice(IReadOnlyList<Guid> UserIds, string Kind, string Title, string Body, string Target, Guid TargetId);

/// <summary>What each side is told about a rent order, and when. Plain, specific sentences, like the Service side's.</summary>
public static class RentNotices
{
    private const string OrderTarget = "RentalOrder";
    private const string ChatTarget = "RentalOrderChat";

    private static readonly TimeSpan IndiaOffset = TimeSpan.FromMinutes(330);

    /// <summary>A customer booked in the app: the business is told.</summary>
    public static AreaNotice Booked(RentalOrder order, string itemName)
    {
        var body = $"{order.CustomerName} booked {Pieces(order, itemName)} for {Dates(order)}.";
        if (order.Status == RentalOrderStatus.AwaitingAdvance)
        {
            body += " The booking is held until the advance is paid.";
        }

        return new([order.OwnerUserId], "RentalBooked", "New rent booking", body, OrderTarget, order.Id);
    }

    /// <summary>The customer paid the advance online: the business is told the booking is confirmed.</summary>
    public static AreaNotice AdvancePaid(RentalOrder order, string itemName, decimal amount) =>
        new([order.OwnerUserId], "RentalAdvancePaid", "Rent advance paid",
            $"{order.CustomerName} paid the {RentalMoney.Text(amount)} advance for {Pieces(order, itemName)} ({Dates(order)}). The booking is confirmed.",
            OrderTarget, order.Id);

    /// <summary>The customer cancelled: the business is told the pieces are free again.</summary>
    public static AreaNotice CancelledByCustomer(RentalOrder order, string itemName) =>
        new([order.OwnerUserId], "RentalCancelledByCustomer", "Rent booking cancelled",
            $"{order.CustomerName} cancelled {Pieces(order, itemName)} for {Dates(order)}.",
            OrderTarget, order.Id);

    /// <summary>
    /// The business moved an app order on: the customer is told. Null for an order the business took
    /// offline, which has no customer account to tell.
    /// </summary>
    public static AreaNotice? UpdatedByBusiness(RentalOrder order, string itemName)
    {
        if (order.CustomerUserId is not { } customer)
        {
            return null;
        }

        var (title, body) = order.Status switch
        {
            RentalOrderStatus.Booked => ("Rent booking confirmed", $"Your booking of {Pieces(order, itemName)} for {Dates(order)} is confirmed."),
            RentalOrderStatus.OnRent => ("Your rental is on its way", $"{Pieces(order, itemName)} for {Dates(order)} has been sent out."),
            RentalOrderStatus.Returned => ("Rental returned", $"{Pieces(order, itemName)} for {Dates(order)} is marked returned. Thank you for renting."),
            RentalOrderStatus.Cancelled => ("Rent booking cancelled", $"The business cancelled your booking of {Pieces(order, itemName)} for {Dates(order)}."),
            _ => ("Rent order updated", $"Your booking of {Pieces(order, itemName)} for {Dates(order)} was updated."),
        };

        return new([customer], "RentalOrderUpdated", title, body, OrderTarget, order.Id);
    }

    /// <summary>An unpaid advance ran out of time: the customer is told the pieces were let go.</summary>
    public static AreaNotice? Lapsed(RentalOrder order, string itemName) =>
        order.CustomerUserId is { } customer
            ? new([customer], "RentalOrderUpdated", "Rent booking released",
                $"Your booking of {Pieces(order, itemName)} for {Dates(order)} was released because the advance wasn't paid in time.",
                OrderTarget, order.Id)
            : null;

    /// <summary>
    /// A message on an order, to the other side: the business sees who wrote; the customer sees which
    /// rental it is about. Null when the other side has no account (an offline order's customer).
    /// </summary>
    public static AreaNotice? Message(RentalOrder order, string itemName, bool fromBusiness, string text)
    {
        var preview = text.Trim();
        if (preview.Length > 120)
        {
            preview = string.Concat(preview.AsSpan(0, 119).TrimEnd(), "…");
        }

        if (fromBusiness)
        {
            return order.CustomerUserId is { } customer
                ? new([customer], "RentalMessage", $"Message about {itemName}", preview, ChatTarget, order.Id)
                : null;
        }

        return new([order.OwnerUserId], "RentalMessage", order.CustomerName, preview, ChatTarget, order.Id);
    }

    private static string Pieces(RentalOrder order, string itemName) =>
        order.Quantity == 1 ? itemName : $"{order.Quantity} × {itemName}";

    /// <summary>"6 Dec" or "6–7 Dec" or "30 Nov–2 Dec", in India's dates.</summary>
    public static string Dates(RentalOrder order)
    {
        var start = order.StartDate.ToOffset(IndiaOffset);
        var end = order.EndDate.ToOffset(IndiaOffset);
        var culture = CultureInfo.InvariantCulture;
        if (start.Date == end.Date)
        {
            return start.ToString("d MMM", culture);
        }

        return start.Month == end.Month && start.Year == end.Year
            ? $"{start.ToString("%d", culture)}–{end.ToString("d MMM", culture)}"
            : $"{start.ToString("d MMM", culture)}–{end.ToString("d MMM", culture)}";
    }
}
