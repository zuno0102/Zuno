namespace Zuno.Application.Common.Interfaces;

/// <summary>A store purchase the store itself confirmed as paid.</summary>
/// <param name="TransactionId">Google's order id or Apple's transaction id: unique per purchase.</param>
public record StoreReceipt(string TransactionId, string ProductId, DateTimeOffset PurchasedAt);

/// <summary>Checks a Google Play purchase with Google, and marks it used so it can be bought again.</summary>
public interface IGooglePlayReceipts
{
    bool IsConfigured { get; }

    /// <summary>The paid purchase behind <paramref name="purchaseToken"/>; throws a <c>DomainException</c> otherwise.</summary>
    Task<StoreReceipt> VerifyAsync(string productId, string purchaseToken, CancellationToken cancellationToken);

    /// <summary>
    /// Marks the purchase as used up. Until this happens Google treats it as undelivered and refunds it
    /// after three days, so it is retried whenever the same purchase is sent again.
    /// </summary>
    Task ConsumeAsync(string productId, string purchaseToken, CancellationToken cancellationToken);

    /// <summary>Purchases Google refunded, cancelled or charged back since <paramref name="since"/> (at most 30 days back).</summary>
    Task<IReadOnlyList<VoidedPurchase>> VoidedSinceAsync(DateTimeOffset since, CancellationToken cancellationToken);
}

/// <summary>A Google Play purchase that was refunded, cancelled or charged back.</summary>
public record VoidedPurchase(string PurchaseToken, string? OrderId, DateTimeOffset VoidedAt);

/// <summary>An App Store Server Notification: what happened, and to which transaction.</summary>
public record AppStoreNotification(string Type, string? Subtype, StoreReceipt? Transaction, DateTimeOffset SignedAt);

/// <summary>Checks an App Store purchase: Apple's signed transaction (StoreKit 2).</summary>
public interface IAppStoreReceipts
{
    bool IsConfigured { get; }

    /// <summary>The paid purchase in <paramref name="signedTransaction"/>; throws a <c>DomainException</c> otherwise.</summary>
    StoreReceipt Verify(string signedTransaction);

    /// <summary>Reads Apple's signed notification (V2), checked like a transaction; throws when not genuine.</summary>
    AppStoreNotification ReadNotification(string signedPayload);
}
