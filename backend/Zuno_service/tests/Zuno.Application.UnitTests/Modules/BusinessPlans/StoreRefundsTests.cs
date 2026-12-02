using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Zuno.Application.Common.Interfaces;
using Zuno.Application.Modules.BusinessPlans;
using Zuno.Domain.Entities;
using Zuno.Domain.Enums;

namespace Zuno.Application.UnitTests.Modules.BusinessPlans;

/// <summary>
/// A store refund takes back exactly what the purchase bought: the plan ends now (or never starts),
/// renewals queued after it move earlier by the days removed, a hiring fee shortens its listing, and
/// nothing ever ends before now. Reported twice, it acts once; unknown purchases are left alone.
/// </summary>
public class StoreRefundsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Owner = Guid.NewGuid();
    private static readonly Guid PlanId = Guid.NewGuid();

    private readonly List<StorePurchase> _purchases = [];
    private readonly List<BusinessSubscription> _subscriptions = [];
    private readonly List<Vacancy> _vacancies = [];
    private readonly Mock<IApplicationDbContext> _db = new();

    public StoreRefundsTests()
    {
        _db.Setup(d => d.StorePurchases).Returns(() => TestDbSet.Over(_purchases));
        _db.Setup(d => d.BusinessSubscriptions).Returns(() => TestDbSet.Over(_subscriptions));
        _db.Setup(d => d.Vacancies).Returns(() => TestDbSet.Over(_vacancies));
    }

    private StoreRefunds Refunds()
    {
        var clock = new Mock<IDateTimeProvider>();
        clock.Setup(c => c.UtcNow).Returns(Now);
        return new StoreRefunds(_db.Object, clock.Object, NullLogger<StoreRefunds>.Instance);
    }

    private BusinessSubscription Plan(DateTimeOffset starts, int days)
    {
        var plan = new BusinessSubscription
        {
            OwnerUserId = Owner,
            PlanId = PlanId,
            State = SubscriptionStatus.Active,
            StartsAt = starts,
            EndsAt = starts.AddDays(days),
            DurationDays = days,
        };
        _subscriptions.Add(plan);
        return plan;
    }

    private StorePurchase Bought(Guid target, StorePurchaseKind kind, int days, string transaction = "GPA.1", string? token = null)
    {
        var purchase = new StorePurchase
        {
            Channel = PaymentChannel.GooglePlay,
            StoreTransactionId = transaction,
            PurchaseToken = token,
            OwnerUserId = Owner,
            Kind = kind,
            TargetId = target,
            Days = days,
        };
        _purchases.Add(purchase);
        return purchase;
    }

    private Task<bool> Refund(string? transaction = "GPA.1", string? token = null) =>
        Refunds().RefundAsync(PaymentChannel.GooglePlay, transaction, token, Now, CancellationToken.None);

    [Fact]
    public async Task ARunningPlan_EndsNow()
    {
        var plan = Plan(Now.AddDays(-10), 30);
        var purchase = Bought(plan.Id, StorePurchaseKind.Plan, 30);

        (await Refund()).Should().BeTrue();

        plan.EndsAt.Should().Be(Now, "the 20 days left are taken back; the 10 used can't be");
        purchase.RefundedAt.Should().Be(Now);
    }

    [Fact]
    public async Task ARenewalNotStartedYet_NeverRuns_AndLaterRenewalsMoveUp()
    {
        var current = Plan(Now.AddDays(-5), 30);          // runs to now + 25
        var refunded = Plan(current.EndsAt!.Value, 30);   // queued: now + 25 → now + 55
        var after = Plan(refunded.EndsAt!.Value, 30);     // queued: now + 55 → now + 85
        Bought(refunded.Id, StorePurchaseKind.Plan, 30);

        await Refund();

        current.EndsAt.Should().Be(Now.AddDays(25), "a different purchase, untouched");
        refunded.EndsAt.Should().Be(refunded.StartsAt, "never starts");
        after.StartsAt.Should().Be(Now.AddDays(25), "moves up by the 30 days removed");
        after.EndsAt.Should().Be(Now.AddDays(55));
    }

    [Fact]
    public async Task AnEndedPlan_HasNothingLeftToTakeBack()
    {
        var plan = Plan(Now.AddDays(-40), 30);
        Bought(plan.Id, StorePurchaseKind.Plan, 30);

        await Refund();

        plan.EndsAt.Should().Be(Now.AddDays(-10), "it never ends later or earlier than it did");
    }

    [Fact]
    public async Task AHiringFee_ShortensTheListingByItsDays_NotBeforeNow()
    {
        var vacancy = new Vacancy { ExpiresAt = Now.AddDays(50) };
        _vacancies.Add(vacancy);
        Bought(vacancy.Id, StorePurchaseKind.HiringFee, 30);

        await Refund();

        vacancy.ExpiresAt.Should().Be(Now.AddDays(20));
    }

    [Fact]
    public async Task AHiringFeeMostlyUsed_EndsTheListingNow()
    {
        var vacancy = new Vacancy { ExpiresAt = Now.AddDays(5) };
        _vacancies.Add(vacancy);
        Bought(vacancy.Id, StorePurchaseKind.HiringFee, 30);

        await Refund();

        vacancy.ExpiresAt.Should().Be(Now);
    }

    [Fact]
    public async Task ReportedTwice_ActsOnce()
    {
        var plan = Plan(Now.AddDays(-10), 30);
        var later = Plan(plan.EndsAt!.Value, 30);
        Bought(plan.Id, StorePurchaseKind.Plan, 30);

        await Refund();
        var laterStart = later.StartsAt;
        (await Refund()).Should().BeTrue();

        later.StartsAt.Should().Be(laterStart, "the second report moves nothing again");
    }

    [Fact]
    public async Task FoundByGooglesPurchaseToken()
    {
        var plan = Plan(Now.AddDays(-1), 30);
        Bought(plan.Id, StorePurchaseKind.Plan, 30, transaction: "GPA.9", token: "tok-9");

        (await Refund(transaction: null, token: "tok-9")).Should().BeTrue();

        plan.EndsAt.Should().Be(Now);
    }

    [Fact]
    public async Task APurchaseThatIsNotZunos_IsIgnored() =>
        (await Refund("GPA.unknown")).Should().BeFalse();

    [Theory]
    [InlineData("zuno.plan.all3_monthly", true)]
    [InlineData("zuno.hiring.30d", true)]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("Zuno.Plan", false)]
    [InlineData("zuno-plan", false)]
    [InlineData(".zuno", false)]
    public void StoreProductIds_FollowGooglePlaysRules(string? id, bool valid) =>
        StoreProductIds.IsValid(id).Should().Be(valid);
}
