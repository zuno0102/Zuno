using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Zuno.Application.Common.Interfaces;
using Zuno.Application.Modules.Vacancies.Common;
using Zuno.Application.Modules.Vacancies.DTOs;
using Zuno.Domain.Entities;
using Zuno.Domain.Enums;
using Zuno.Domain.Exceptions;

namespace Zuno.Application.Modules.BusinessPlans;

/// <summary>
/// A plan bought in the Android or iPhone app: the store's receipt for it. <see cref="Token"/> is
/// Google's purchase token, or Apple's signed transaction.
/// </summary>
public record ConfirmStorePlanPurchaseCommand(Guid PlanId, PaymentChannel Channel, string ProductId, string Token)
    : IRequest<BusinessPlanDto>;

/// <summary>A hiring-post fee bought in the Android or iPhone app.</summary>
public record ConfirmStoreHiringFeeCommand(Guid VacancyId, Guid FeePlanId, PaymentChannel Channel, string ProductId, string Token)
    : IRequest<VacancyDto>;

public class ConfirmStorePlanPurchaseCommandValidator : AbstractValidator<ConfirmStorePlanPurchaseCommand>
{
    public ConfirmStorePlanPurchaseCommandValidator()
    {
        RuleFor(x => x.PlanId).NotEmpty();
        RuleFor(x => x.Channel).Must(StorePurchaseRules.IsStore).WithMessage("Choose Google Play or the App Store.");
        RuleFor(x => x.ProductId).NotEmpty().MaximumLength(StorePurchaseFields.ProductIdMaxLength);
        RuleFor(x => x.Token).NotEmpty().MaximumLength(20_000);
    }
}

public class ConfirmStoreHiringFeeCommandValidator : AbstractValidator<ConfirmStoreHiringFeeCommand>
{
    public ConfirmStoreHiringFeeCommandValidator()
    {
        RuleFor(x => x.VacancyId).NotEmpty();
        RuleFor(x => x.FeePlanId).NotEmpty();
        RuleFor(x => x.Channel).Must(StorePurchaseRules.IsStore).WithMessage("Choose Google Play or the App Store.");
        RuleFor(x => x.ProductId).NotEmpty().MaximumLength(StorePurchaseFields.ProductIdMaxLength);
        RuleFor(x => x.Token).NotEmpty().MaximumLength(20_000);
    }
}

public static class StorePurchaseRules
{
    public const string NotSold = "This isn't sold in this app. Pick another option.";

    public const string Used = "This store purchase was already used.";

    public const string StoreOff = "Buying in this app isn't available yet.";

    public static bool IsStore(PaymentChannel channel) => channel is PaymentChannel.GooglePlay or PaymentChannel.AppStore;

    /// <summary>The product a plan or fee is sold as in <paramref name="channel"/>'s store.</summary>
    public static string? ProductFor(PaymentChannel channel, string? playProductId, string? appStoreProductId) =>
        channel == PaymentChannel.GooglePlay ? playProductId : appStoreProductId;
}

/// <summary>
/// Checks a store receipt once for both plans and hiring fees: the store confirms it, it is for the
/// product being bought, and it has not paid for anything before.
/// </summary>
public class StoreReceiptChecker(
    IApplicationDbContext dbContext,
    IGooglePlayReceipts googlePlay,
    IAppStoreReceipts appStore,
    ILogger<StoreReceiptChecker> logger)
{
    /// <summary>
    /// The confirmed receipt, and the purchase it already paid for when this is the same receipt sent
    /// again by the same business (null the first time).
    /// </summary>
    public async Task<(StoreReceipt Receipt, StorePurchase? Earlier)> CheckAsync(
        Guid owner, PaymentChannel channel, string? expectedProductId, string productId, string token,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(expectedProductId) || !string.Equals(expectedProductId, productId, StringComparison.Ordinal))
        {
            throw new DomainException(StorePurchaseRules.NotSold);
        }

        var receipt = channel switch
        {
            PaymentChannel.GooglePlay when googlePlay.IsConfigured =>
                await googlePlay.VerifyAsync(productId, token, cancellationToken),
            PaymentChannel.AppStore when appStore.IsConfigured => appStore.Verify(token),
            _ => throw new DomainException(StorePurchaseRules.StoreOff),
        };

        // The store's own record decides what was bought, not what the app said.
        if (!string.Equals(receipt.ProductId, productId, StringComparison.Ordinal))
        {
            throw new DomainException(StorePurchaseRules.NotSold);
        }

        var earlier = await dbContext.StorePurchases
            .FirstOrDefaultAsync(p => p.Channel == channel && p.StoreTransactionId == receipt.TransactionId, cancellationToken);
        if (earlier is not null && earlier.OwnerUserId != owner)
        {
            throw new DomainException(StorePurchaseRules.Used);
        }

        return (receipt, earlier);
    }

    /// <summary>Google: marks the purchase used. Never fails the request; a retry or the next send tries again.</summary>
    public async Task SettleAsync(PaymentChannel channel, string productId, string token, CancellationToken cancellationToken)
    {
        if (channel != PaymentChannel.GooglePlay)
        {
            return;
        }

        try
        {
            await googlePlay.ConsumeAsync(productId, token, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "A Google Play purchase of {ProductId} could not be consumed yet; the next send retries.", productId);
        }
    }
}

public class StorePurchaseHandlers(
    ICurrentUserService currentUser,
    IApplicationDbContext dbContext,
    IDateTimeProvider clock,
    StoreReceiptChecker checker,
    PlanReconciler reconciler,
    ISender mediator) :
    IRequestHandler<ConfirmStorePlanPurchaseCommand, BusinessPlanDto>,
    IRequestHandler<ConfirmStoreHiringFeeCommand, VacancyDto>
{
    private Guid Owner => currentUser.UserId ?? throw new UnauthorizedAccessException("User is not authenticated.");

    public async Task<BusinessPlanDto> Handle(ConfirmStorePlanPurchaseCommand request, CancellationToken cancellationToken)
    {
        var owner = Owner;
        var plan = await dbContext.SubscriptionPlans.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == request.PlanId && p.IsActive && !p.IsDefault, cancellationToken)
            ?? throw new DomainException("This plan is not on sale any more. Pick another.");

        var (receipt, earlier) = await checker.CheckAsync(
            owner, request.Channel, StorePurchaseRules.ProductFor(request.Channel, plan.PlayProductId, plan.AppStoreProductId),
            request.ProductId, request.Token, cancellationToken);

        if (earlier is null)
        {
            var now = clock.UtcNow;
            var purchase = BusinessSubscription.Start(owner, plan);
            purchase.PaymentChannel = request.Channel;
            dbContext.BusinessSubscriptions.Add(purchase);
            dbContext.StorePurchases.Add(Record(owner, request, receipt, StorePurchaseKind.Plan, purchase.Id, purchase.DurationDays));
            await reconciler.StartAsync(purchase, receipt.TransactionId, now, cancellationToken);
        }

        await checker.SettleAsync(request.Channel, request.ProductId, request.Token, cancellationToken);
        return await mediator.Send(new GetMyBusinessPlanQuery(), cancellationToken);
    }

    public async Task<VacancyDto> Handle(ConfirmStoreHiringFeeCommand request, CancellationToken cancellationToken)
    {
        var owner = Owner;
        var businessProfileId = await VacancyActor.BusinessProfileIdAsync(currentUser, dbContext, cancellationToken);
        var vacancy = await VacancyActor.OwnedVacancyAsync(dbContext.Vacancies, request.VacancyId, businessProfileId, cancellationToken);
        var plan = await dbContext.VacancyFeePlans.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == request.FeePlanId && p.IsActive, cancellationToken)
            ?? throw new DomainException("This listing option is not on sale any more. Pick another.");

        var (receipt, earlier) = await checker.CheckAsync(
            owner, request.Channel, StorePurchaseRules.ProductFor(request.Channel, plan.PlayProductId, plan.AppStoreProductId),
            request.ProductId, request.Token, cancellationToken);

        var now = clock.UtcNow;
        if (earlier is null)
        {
            vacancy.PriceWith(plan);
            vacancy.RecordPayment(receipt.TransactionId, now);
            vacancy.LastPaymentChannel = request.Channel;
            dbContext.StorePurchases.Add(Record(owner, request.Channel, request.ProductId, request.Token, receipt,
                StorePurchaseKind.HiringFee, vacancy.Id, plan.ListingDays));
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        await checker.SettleAsync(request.Channel, request.ProductId, request.Token, cancellationToken);
        return await VacancyReader.GetAsync(dbContext, vacancy.Id, null, now, cancellationToken);
    }

    private static StorePurchase Record(
        Guid owner, ConfirmStorePlanPurchaseCommand request, StoreReceipt receipt, StorePurchaseKind kind, Guid targetId, int days) =>
        Record(owner, request.Channel, request.ProductId, request.Token, receipt, kind, targetId, days);

    private static StorePurchase Record(
        Guid owner, PaymentChannel channel, string productId, string token, StoreReceipt receipt,
        StorePurchaseKind kind, Guid targetId, int days) => new()
    {
        Channel = channel,
        StoreTransactionId = receipt.TransactionId,
        ProductId = productId,
        OwnerUserId = owner,
        Kind = kind,
        TargetId = targetId,
        PurchasedAt = receipt.PurchasedAt,
        Days = days,
        // Google's refund reports name purchases by token; Apple's carry the transaction id instead.
        PurchaseToken = channel == PaymentChannel.GooglePlay ? token : null,
    };
}
