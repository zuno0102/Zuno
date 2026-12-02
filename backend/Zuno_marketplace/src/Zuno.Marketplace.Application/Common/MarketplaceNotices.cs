using System.Globalization;
using Zuno.Marketplace.Domain.Entities;
using Zuno.Marketplace.Domain.Enums;

namespace Zuno.Marketplace.Application.Common;

/// <summary>
/// Tells somebody about a Marketplace order through Zuno's one bell, which lives in the Service API.
/// </summary>
/// <remarks>
/// Handing a notice over never fails and never waits: it is queued and sent in the background, so an
/// order is never held up, or refused, because the bell is unreachable.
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

/// <summary>What each side is told about a Marketplace order or B2B request. Plain, specific sentences.</summary>
public static class MarketplaceNotices
{
    private const string OrderTarget = "MarketplaceOrder";
    private const string B2BTarget = "MarketplaceB2B";

    /// <summary>A new order the seller has to act on: placed for cash on delivery, or paid online.</summary>
    public static AreaNotice Placed(MarketplaceOrder order)
    {
        var how = order.PaymentMethod == MarketplacePaymentMethod.Online ? "paid online" : "cash on delivery";
        return new([order.OwnerUserId], "MarketplaceOrderPlaced", "New Marketplace order",
            $"{order.CustomerName} ordered {Item(order)} · {Money(order.Amount)}, {how}.", OrderTarget, order.Id);
    }

    /// <summary>The customer cancelled: the seller is told not to send it.</summary>
    public static AreaNotice CancelledByCustomer(MarketplaceOrder order) =>
        new([order.OwnerUserId], "MarketplaceOrderCancelled", "Marketplace order cancelled",
            $"{order.CustomerName} cancelled their order of {Item(order)}.", OrderTarget, order.Id);

    /// <summary>The seller moved the order on: the customer is told where it is.</summary>
    public static AreaNotice UpdatedBySeller(MarketplaceOrder order)
    {
        var item = Item(order);
        var (kind, title, body) = order.Status switch
        {
            MarketplaceOrderStatus.Confirmed => ("MarketplaceOrderUpdated", "Order confirmed", $"The seller confirmed your order of {item}."),
            MarketplaceOrderStatus.Shipped => ("MarketplaceOrderUpdated", "Order shipped",
                $"{item} is on its way with {order.CourierName}. Tracking number {order.TrackingNumber}."),
            MarketplaceOrderStatus.OutForDelivery => ("MarketplaceOrderUpdated", "Out for delivery", $"{item} is out for delivery today."),
            MarketplaceOrderStatus.Delivered => ("MarketplaceOrderUpdated", "Order delivered", $"{item} was delivered. Tap to review it."),
            MarketplaceOrderStatus.Cancelled => ("MarketplaceOrderCancelled", "Order cancelled", $"The seller cancelled your order of {item}."),
            _ => ("MarketplaceOrderUpdated", "Order updated", $"Your order of {item} was updated."),
        };

        return new([order.CustomerUserId], kind, title, body, OrderTarget, order.Id);
    }

    /// <summary>A business asked for a B2B lot: the seller is told who wants how much.</summary>
    public static AreaNotice B2BRequested(MarketplaceB2BRequest request) =>
        new([request.OwnerUserId], "MarketplaceB2BRequested", "New B2B request",
            $"{request.BuyerName} asked for {Quantity(request.Quantity, request.Unit)} of {request.Title}.", B2BTarget, request.Id);

    /// <summary>The seller answered: the buyer is told, and on a yes that the seller may call.</summary>
    public static AreaNotice B2BAnswered(MarketplaceB2BRequest request)
    {
        var seller = string.IsNullOrWhiteSpace(request.SellerName) ? "The seller" : request.SellerName;
        var (title, body) = request.Status == MarketplaceB2BRequestStatus.Accepted
            ? ("B2B request accepted", $"{seller} accepted your request for {request.Title}. They may call you.")
            : ("B2B request declined", $"{seller} declined your request for {request.Title}.");
        return new([request.BuyerUserId], "MarketplaceB2BAnswered", title, body, B2BTarget, request.Id);
    }

    private static string Item(MarketplaceOrder order)
    {
        var name = string.IsNullOrWhiteSpace(order.VariantName) ? order.Title : $"{order.Title} ({order.VariantName})";
        return order.Quantity == 1 ? name : $"{order.Quantity} × {name}";
    }

    private static string Quantity(int quantity, string? unit) =>
        string.IsNullOrWhiteSpace(unit) ? quantity.ToString(CultureInfo.InvariantCulture) : $"{quantity} {unit}";

    private static string Money(decimal amount) => "₹" + amount.ToString("#,##0.##", CultureInfo.InvariantCulture);
}
