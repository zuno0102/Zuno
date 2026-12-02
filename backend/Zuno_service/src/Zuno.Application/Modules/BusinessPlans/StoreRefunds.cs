using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Zuno.Application.Common.Interfaces;
using Zuno.Domain.Entities;
using Zuno.Domain.Enums;

namespace Zuno.Application.Modules.BusinessPlans;

/// <summary>
/// Takes back what a refunded store purchase bought. Google and Apple can refund a buyer without
/// asking Zuno; the days the purchase added come off, and days already used cannot be taken back.
/// </summary>
public class StoreRefunds(IApplicationDbContext dbContext, IDateTimeProvider clock, ILogger<StoreRefunds> logger)
{
    /// <summary>
    /// Reverses the purchase the store names, by transaction id or Google purchase token. False when
    /// it is not one of Zuno's (another app's, or never confirmed); true when reversed now or before.
    /// </summary>
    public async Task<bool> RefundAsync(
        PaymentChannel channel, string? transactionId, string? purchaseToken, DateTimeOffset refundedAt,
        CancellationToken cancellationToken)
    {
        var purchase = await dbContext.StorePurchases.FirstOrDefaultAsync(
            p => p.Channel == channel
                && ((transactionId != null && p.StoreTransactionId == transactionId)
                    || (purchaseToken != null && p.PurchaseToken == purchaseToken)),
            cancellationToken);
        if (purchase is null)
        {
            return false;
        }

        // The same refund reported twice (a retried notification, the next daily check) acts once.
        if (purchase.RefundedAt is not null)
        {
            return true;
        }

        var now = clock.UtcNow;
        switch (purchase.Kind)
        {
            case StorePurchaseKind.Plan:
                await TakeBackPlanAsync(purchase, now, cancellationToken);
                break;
            case StorePurchaseKind.HiringFee:
                await TakeBackHiringFeeAsync(purchase, now, cancellationToken);
                break;
        }

        purchase.RefundedAt = refundedAt;
        await dbContext.SaveChangesAsync(cancellationToken);
        logger.LogInformation(
            "Store refund: {Channel} {Kind} {TargetId} of {Owner} taken back.", channel, purchase.Kind, purchase.TargetId, purchase.OwnerUserId);
        return true;
    }

    /// <summary>
    /// The plan bought ends at once, or never starts if it was a renewal not reached yet. Renewals
    /// queued after it move earlier by the days removed, so nothing else is lost or gained. An ended
    /// plan's listings beyond Basic are paused by the hourly plan check, as for any plan that ends.
    /// </summary>
    private async Task TakeBackPlanAsync(StorePurchase purchase, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var bought = await dbContext.BusinessSubscriptions.FirstOrDefaultAsync(s => s.Id == purchase.TargetId, cancellationToken);
        if (bought is not { StartsAt: { } starts, EndsAt: { } ends })
        {
            return;
        }

        var newEnd = now < starts ? starts : now < ends ? now : ends;
        var removed = ends - newEnd;
        if (removed <= TimeSpan.Zero)
        {
            return;
        }

        bought.EndsAt = newEnd;
        var queued = await dbContext.BusinessSubscriptions
            .Where(s => s.OwnerUserId == bought.OwnerUserId && s.Id != bought.Id && s.PlanId == bought.PlanId
                && s.State == SubscriptionStatus.Active && s.StartsAt >= ends)
            .ToListAsync(cancellationToken);
        foreach (var later in queued)
        {
            // Each keeps its own length; it just starts sooner, but never before now.
            var length = later.EndsAt!.Value - later.StartsAt!.Value;
            var start = later.StartsAt.Value - removed;
            later.StartsAt = start < now ? now : start;
            later.EndsAt = later.StartsAt + length;
        }
    }

    /// <summary>The listing loses the days the fee bought, but never ends before now.</summary>
    private async Task TakeBackHiringFeeAsync(StorePurchase purchase, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var vacancy = await dbContext.Vacancies.FirstOrDefaultAsync(v => v.Id == purchase.TargetId, cancellationToken);
        if (vacancy?.ExpiresAt is not { } expires)
        {
            return;
        }

        var shortened = expires.AddDays(-purchase.Days);
        vacancy.ExpiresAt = shortened < now ? now : shortened;
    }
}

/// <summary>An App Store Server Notification (V2), as Apple posts it.</summary>
public record AppStoreNotificationCommand(string SignedPayload) : IRequest<bool>;

/// <summary>The daily look at Google Play's refunded purchases.</summary>
public record CheckGooglePlayRefundsCommand : IRequest<int>;

public class StoreRefundHandlers(
    IAppStoreReceipts appStore,
    IGooglePlayReceipts googlePlay,
    IDateTimeProvider clock,
    StoreRefunds refunds,
    ILogger<StoreRefundHandlers> logger) :
    IRequestHandler<AppStoreNotificationCommand, bool>,
    IRequestHandler<CheckGooglePlayRefundsCommand, int>
{
    /// <summary>Apple's notifications that take a purchase back.</summary>
    private static readonly string[] Reversals = ["REFUND", "REVOKE"];

    /// <summary>Handles the notification; true when it took something back. Throws only when it is not genuine.</summary>
    public async Task<bool> Handle(AppStoreNotificationCommand request, CancellationToken cancellationToken)
    {
        if (!appStore.IsConfigured)
        {
            return false;
        }

        var notification = appStore.ReadNotification(request.SignedPayload);
        if (!Reversals.Contains(notification.Type) || notification.Transaction is not { } transaction)
        {
            // Other kinds (a test notification, consumption requests) need nothing from Zuno.
            return false;
        }

        return await refunds.RefundAsync(
            PaymentChannel.AppStore, transaction.TransactionId, null, notification.SignedAt, cancellationToken);
    }

    /// <summary>How many of Zuno's purchases were taken back.</summary>
    public async Task<int> Handle(CheckGooglePlayRefundsCommand request, CancellationToken cancellationToken)
    {
        if (!googlePlay.IsConfigured)
        {
            return 0;
        }

        // Google keeps 30 days; each run reads them all, and purchases already reversed are skipped.
        var voided = await googlePlay.VoidedSinceAsync(clock.UtcNow.AddDays(-30), cancellationToken);
        var reversed = 0;
        foreach (var item in voided)
        {
            if (await refunds.RefundAsync(PaymentChannel.GooglePlay, item.OrderId, item.PurchaseToken, item.VoidedAt, cancellationToken))
            {
                reversed++;
            }
        }

        if (voided.Count > 0)
        {
            logger.LogInformation("Google Play refunds: {Voided} reported, {Matched} of them Zuno's purchases (taken back now or before).", voided.Count, reversed);
        }

        return reversed;
    }
}
