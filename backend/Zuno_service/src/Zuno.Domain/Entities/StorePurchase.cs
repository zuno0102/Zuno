using Zuno.Domain.Common;
using Zuno.Domain.Enums;

namespace Zuno.Domain.Entities;

/// <summary>
/// One Google Play or App Store purchase, recorded once its receipt was checked. Its store id is
/// unique per channel, so the same receipt sent twice (a retry, a resumed purchase) pays once.
/// </summary>
public class StorePurchase : BaseEntity
{
    public PaymentChannel Channel { get; set; }

    /// <summary>Google's order id or Apple's transaction id.</summary>
    public string StoreTransactionId { get; set; } = string.Empty;

    public string ProductId { get; set; } = string.Empty;

    public Guid OwnerUserId { get; set; }

    public StorePurchaseKind Kind { get; set; }

    /// <summary>The plan purchase (<see cref="BusinessSubscription"/>) or the vacancy it paid for.</summary>
    public Guid TargetId { get; set; }

    public DateTimeOffset PurchasedAt { get; set; }

    /// <summary>The days it bought, so a refund takes back exactly these.</summary>
    public int Days { get; set; }

    /// <summary>The store's purchase token (Google); a refund report names the purchase by it.</summary>
    public string? PurchaseToken { get; set; }

    /// <summary>When the store said it refunded or revoked this purchase; its days were taken back then.</summary>
    public DateTimeOffset? RefundedAt { get; set; }
}

/// <summary>The shape of a store purchase, used the same way by the code and the database.</summary>
public static class StorePurchaseFields
{
    public const int TransactionIdMaxLength = 200;

    public const int ProductIdMaxLength = 100;

    public const int PurchaseTokenMaxLength = 2000;
}
