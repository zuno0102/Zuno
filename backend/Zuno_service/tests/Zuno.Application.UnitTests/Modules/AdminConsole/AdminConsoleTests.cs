using FluentAssertions;
using FluentValidation.TestHelper;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Zuno.Application.Common.Interfaces;
using Zuno.Application.Modules.Admin.Queries.GetBusinessesForReview;
using Zuno.Application.Modules.AdminConsole;
using Zuno.Domain.Entities;
using Zuno.Domain.Enums;

namespace Zuno.Application.UnitTests.Modules.AdminConsole;

/// <summary>
/// The Super Admin console's numbers: how businesses are counted (active, paid, free), how money is
/// added up per type and channel, renewal dates and reminders, and the banner rules' limits.
/// </summary>
public class AdminConsoleTests
{
    // 2 Dec 2026, 10:00 in India.
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 4, 30, 0, TimeSpan.Zero);

    private readonly Mock<IApplicationDbContext> _db = new();
    private readonly Mock<IDateTimeProvider> _clock = new();
    private readonly List<BusinessOwnerProfile> _businesses = [];
    private readonly List<BusinessSubscription> _subscriptions = [];
    private readonly List<User> _users = [];
    private readonly List<RefreshToken> _tokens = [];
    private readonly List<ContentReport> _reports = [];
    private readonly List<RenewalItem> _renewals = [];
    private readonly List<StorePurchase> _storePurchases = [];
    private readonly List<Vacancy> _vacancies = [];

    private static readonly Role BusinessRole = new() { Name = nameof(UserRoleType.BusinessOwner) };
    private static readonly Role CustomerRole = new() { Name = nameof(UserRoleType.Customer) };
    private static readonly Role WorkerRole = new() { Name = nameof(UserRoleType.Worker) };
    private static readonly Role AdminRole = new() { Name = nameof(UserRoleType.SuperAdmin) };

    public AdminConsoleTests()
    {
        _clock.Setup(c => c.UtcNow).Returns(Now);
        _db.Setup(d => d.BusinessOwnerProfiles).Returns(() => TestDbSet.Over(_businesses));
        _db.Setup(d => d.BusinessSubscriptions).Returns(() => TestDbSet.Over(_subscriptions));
        _db.Setup(d => d.Users).Returns(() => TestDbSet.Over(_users));
        _db.Setup(d => d.RefreshTokens).Returns(() => TestDbSet.Over(_tokens));
        _db.Setup(d => d.ContentReports).Returns(() => TestDbSet.Over(_reports));
        _db.Setup(d => d.RenewalItems).Returns(() => TestDbSet.Over(_renewals));
        _db.Setup(d => d.StorePurchases).Returns(() => TestDbSet.Over(_storePurchases));
        _db.Setup(d => d.Vacancies).Returns(() => TestDbSet.Over(_vacancies));
    }

    private BusinessOwnerProfile Business(
        VerificationStatus status, DateTimeOffset? lastLogin = null, DateTimeOffset? lastRefresh = null, decimal? runningPlan = null, string name = "Shop")
    {
        var user = new User { Id = Guid.NewGuid(), FirstName = name, LastName = "Owner", Role = BusinessRole, IsActive = true, LastLoginDate = lastLogin };
        if (lastRefresh is { } refreshed)
        {
            var token = new RefreshToken { UserId = user.Id, CreatedDate = refreshed };
            user.RefreshTokens.Add(token);
            _tokens.Add(token);
        }

        var profile = new BusinessOwnerProfile { Id = Guid.NewGuid(), UserId = user.Id, User = user, BusinessName = name, VerificationStatus = status };
        _businesses.Add(profile);
        _users.Add(user);
        if (runningPlan is { } amount)
        {
            _subscriptions.Add(new BusinessSubscription
            {
                OwnerUserId = user.Id, PlanName = "All 3", Amount = amount, State = SubscriptionStatus.Active,
                StartsAt = Now.AddDays(-5), EndsAt = Now.AddDays(25), Plan = new SubscriptionPlan { Period = PlanPeriod.Monthly },
                IncludesService = true, IncludesRent = true, IncludesMarketplace = true,
            });
        }

        return profile;
    }

    private void Person(Role role, int daysAgo, bool active = true) =>
        _users.Add(new User { Id = Guid.NewGuid(), Role = role, IsActive = active, CreatedDate = Now.AddDays(-daysAgo) });

    private AdminOverviewQueryHandler Overview() => new(_db.Object, _clock.Object);

    // ---- Overview ---------------------------------------------------------------------------

    [Fact]
    public async Task Overview_SortsBusinessesByApprovalUseAndPlan()
    {
        Business(VerificationStatus.Pending);
        Business(VerificationStatus.Rejected);
        Business(VerificationStatus.Verified, lastLogin: Now.AddDays(-2), runningPlan: 699m);         // active, paid
        Business(VerificationStatus.Verified, lastLogin: Now.AddDays(-60), lastRefresh: Now.AddDays(-1)); // active through a session refresh, free
        Business(VerificationStatus.Verified, lastLogin: Now.AddDays(-45), runningPlan: 0m);          // inactive, on a plan given free
        Business(VerificationStatus.Verified);                                                          // never used: inactive, free

        var counts = (await Overview().Handle(new AdminOverviewQuery(), default)).Businesses;

        counts.Total.Should().Be(6);
        counts.WaitingApproval.Should().Be(1);
        counts.Rejected.Should().Be(1);
        counts.Active.Should().Be(2);
        counts.Inactive.Should().Be(2);
        counts.OnPaidPlan.Should().Be(2);
        counts.GivenFree.Should().Be(1);
        counts.OnFreePlan.Should().Be(2);
    }

    [Fact]
    public async Task Overview_CountsCustomersAndWorkers_NotDeletedOnes_AndWhoJoinedThisWeek()
    {
        Person(CustomerRole, daysAgo: 2);
        Person(CustomerRole, daysAgo: 20);
        Person(CustomerRole, daysAgo: 1, active: false); // a deleted account, kept anonymised
        Person(WorkerRole, daysAgo: 3);

        var overview = await Overview().Handle(new AdminOverviewQuery(), default);

        overview.Customers.Total.Should().Be(2);
        overview.Customers.NewThisWeek.Should().Be(1);
        overview.Workers.Total.Should().Be(1);
        overview.Workers.NewThisWeek.Should().Be(1);
    }

    [Fact]
    public async Task Overview_ListsOpenReportsAndRenewalsDueWithin30Days()
    {
        _reports.Add(new ContentReport { Status = ReportStatus.Open, CreatedAt = Now.AddHours(-30) });
        _reports.Add(new ContentReport { Status = ReportStatus.Open, CreatedAt = Now.AddHours(-2) });
        _reports.Add(new ContentReport { Status = ReportStatus.Dismissed, CreatedAt = Now.AddDays(-9) });
        _renewals.Add(new RenewalItem { Name = "Domain", RenewsOn = new DateOnly(2026, 12, 14) });
        _renewals.Add(new RenewalItem { Name = "Render", RenewsOn = new DateOnly(2026, 11, 30) });
        _renewals.Add(new RenewalItem { Name = "Apple", RenewsOn = new DateOnly(2027, 11, 2) });
        _renewals.Add(new RenewalItem { Name = "Old", RenewsOn = new DateOnly(2026, 12, 3), IsArchived = true });

        var attention = (await Overview().Handle(new AdminOverviewQuery(), default)).Attention;

        attention.OpenReports.Should().Be(2);
        attention.OldestOpenReportAt.Should().Be(Now.AddHours(-30));
        attention.BannersWaitingReview.Should().Be(0);
        attention.RenewalsDue.Select(r => (r.Name, r.DaysLeft)).Should().Equal(("Render", -2), ("Domain", 12));
    }

    // ---- Revenue ----------------------------------------------------------------------------

    [Fact]
    public void Revenue_AddsUpPerTypeAndChannel_TakingStoreFeesAndRefundsOff()
    {
        var at = Now.AddDays(-1);
        var rows = RevenueLedger.Rows(
        [
            new RevenueSale(at, RevenueTypes.MonthlyPlans, PaymentChannel.Razorpay, 699m, null),
            new RevenueSale(at, RevenueTypes.MonthlyPlans, PaymentChannel.GooglePlay, 200m, null),
            new RevenueSale(at, RevenueTypes.MonthlyPlans, PaymentChannel.AppStore, 100m, Now),
            new RevenueSale(at, RevenueTypes.YearlyPlans, PaymentChannel.Razorpay, 6999m, null),
            new RevenueSale(at, RevenueTypes.HiringPosts, PaymentChannel.GooglePlay, 100m, null),
        ]);

        var monthly = rows.Single(r => r.Type == RevenueTypes.MonthlyPlans);
        monthly.Sales.Should().Be(3);
        monthly.Website.Should().Be(699m);
        monthly.GooglePlay.Should().Be(200m);
        monthly.AppStore.Should().Be(100m);
        monthly.StoreFees.Should().Be(30m, "15% of the Google sale; the refunded Apple sale keeps no fee");
        monthly.Refunds.Should().Be(100m);
        monthly.Net.Should().Be(699m + 170m);

        rows.Single(r => r.Type == RevenueTypes.HiringPosts).Net.Should().Be(85m);
        rows.Select(r => r.Type).Should().Equal(RevenueTypes.All);
        rows.Single(r => r.Type == RevenueTypes.BannerPlans).OnSale.Should().BeFalse();

        var total = RevenueLedger.Total(rows);
        total.Net.Should().Be(699m + 170m + 6999m + 85m);
        total.Sales.Should().Be(5);
    }

    [Fact]
    public async Task Revenue_CountsPaidPlansAndHiringPosts_NotFreeGiftsOrUnpaid_AndKnowsStoreRefunds()
    {
        var monthly = new SubscriptionPlan { Period = PlanPeriod.Monthly };
        var annual = new SubscriptionPlan { Period = PlanPeriod.Annual };
        var refunded = new BusinessSubscription { Id = Guid.NewGuid(), Amount = 229m, PaidAt = Now.AddDays(-1), PaymentChannel = PaymentChannel.GooglePlay, Plan = monthly };
        _subscriptions.AddRange(
        [
            new BusinessSubscription { Amount = 699m, PaidAt = Now.AddHours(-3), PaymentChannel = PaymentChannel.Razorpay, Plan = monthly },
            new BusinessSubscription { Amount = 6999m, PaidAt = Now.AddDays(-1), PaymentChannel = PaymentChannel.Razorpay, Plan = annual },
            new BusinessSubscription { Amount = 0m, PaidAt = Now.AddDays(-1), Plan = monthly },       // given free
            new BusinessSubscription { Amount = 199m, PaidAt = null, Plan = monthly },                // never paid
            new BusinessSubscription { Amount = 199m, PaidAt = Now.AddDays(-40), Plan = monthly },    // last month
            refunded,
        ]);
        _storePurchases.Add(new StorePurchase { Kind = StorePurchaseKind.Plan, TargetId = refunded.Id, RefundedAt = Now });
        _vacancies.Add(new Vacancy { PaidCount = 2, FeeAmount = 99m, PublishedAt = Now.AddDays(-1), LastPaymentChannel = PaymentChannel.Razorpay });
        _vacancies.Add(new Vacancy { PaidCount = 0, FeeAmount = 99m });

        var revenue = await new AdminRevenueHandlers(new RevenueLedger(_db.Object), _clock.Object)
            .Handle(new AdminRevenueQuery(RevenuePeriods.Month), default);

        var monthlyRow = revenue.Rows.Single(r => r.Type == RevenueTypes.MonthlyPlans);
        monthlyRow.Sales.Should().Be(2);
        monthlyRow.Refunds.Should().Be(229m);
        monthlyRow.Net.Should().Be(699m);
        revenue.Rows.Single(r => r.Type == RevenueTypes.YearlyPlans).Net.Should().Be(6999m);
        var hiring = revenue.Rows.Single(r => r.Type == RevenueTypes.HiringPosts);
        hiring.Sales.Should().Be(2);
        hiring.Net.Should().Be(198m);
        revenue.From.Should().Be(new DateTimeOffset(2026, 11, 30, 18, 30, 0, TimeSpan.Zero), "1 December, midnight in India");
    }

    [Fact]
    public void Revenue_PeriodMustBeKnown() =>
        new AdminRevenueQueryValidator().TestValidate(new AdminRevenueQuery("week")).ShouldHaveValidationErrorFor(x => x.Period);

    [Fact]
    public async Task RevenueByMonth_GivesOneRowPerMonth_OldestFirst()
    {
        var plan = new SubscriptionPlan { Period = PlanPeriod.Monthly };
        _subscriptions.Add(new BusinessSubscription { Amount = 199m, PaidAt = Now.AddDays(-10), Plan = plan }); // 22 Nov
        _subscriptions.Add(new BusinessSubscription { Amount = 699m, PaidAt = Now.AddHours(-1), Plan = plan });

        var months = await new AdminRevenueHandlers(new RevenueLedger(_db.Object), _clock.Object)
            .Handle(new AdminRevenueByMonthQuery(3), default);

        months.Select(m => m.Month).Should().Equal("2026-10", "2026-11", "2026-12");
        months.Select(m => m.Total).Should().Equal(0m, 199m, 699m);
    }

    // ---- Renewals ---------------------------------------------------------------------------

    [Theory]
    [InlineData(RenewalRepeat.Monthly, "2027-01-31", "2027-02-28")]
    [InlineData(RenewalRepeat.Yearly, "2026-12-14", "2027-12-14")]
    public void Renewed_MovesTheDateOn(RenewalRepeat repeat, string from, string to)
    {
        var item = new RenewalItem { RenewsOn = DateOnly.Parse(from), Repeat = repeat, LastReminderKey = "x" };

        item.MarkRenewed();

        item.RenewsOn.Should().Be(DateOnly.Parse(to));
        item.LastReminderKey.Should().BeNull("the new date's reminders start afresh");
        item.IsArchived.Should().BeFalse();
    }

    [Fact]
    public void Renewed_AOneOffIsArchived()
    {
        var item = new RenewalItem { RenewsOn = new DateOnly(2026, 12, 14), Repeat = RenewalRepeat.Once };

        item.MarkRenewed();

        item.IsArchived.Should().BeTrue();
    }

    [Theory]
    [InlineData(45, null)]
    [InlineData(30, ":30")]
    [InlineData(12, ":30")]
    [InlineData(7, ":7")]
    [InlineData(3, ":7")]
    [InlineData(1, ":1")]
    [InlineData(0, ":0")]
    [InlineData(-2, ":late")]
    public void ReminderStage_ForDaysLeft(int daysLeft, string? stage)
    {
        var today = new DateOnly(2026, 12, 2);

        var key = RenewalReminders.KeyFor(today.AddDays(daysLeft), today);

        if (stage is null)
        {
            key.Should().BeNull();
        }
        else
        {
            key.Should().Contain(stage);
        }
    }

    [Fact]
    public async Task Reminders_GoToEverySuperAdminOnce_AndOverdueOnesEveryDay()
    {
        var notifications = new Mock<INotificationSender>();
        var email = new Mock<IEmailService>();
        var admin = new User { Id = Guid.NewGuid(), Email = "admin@zuno.test", Role = AdminRole, IsActive = true };
        _users.Add(admin);
        _users.Add(new User { Id = Guid.NewGuid(), Email = "c@zuno.test", Role = CustomerRole, IsActive = true });
        var domain = new RenewalItem { Name = "Domain", RenewsOn = new DateOnly(2026, 12, 9), Cost = "₹899" };
        var render = new RenewalItem { Name = "Render", RenewsOn = new DateOnly(2026, 11, 30) };
        var apple = new RenewalItem { Name = "Apple", RenewsOn = new DateOnly(2027, 6, 1) };
        _renewals.AddRange([domain, render, apple]);
        var reminders = new RenewalReminders(_db.Object, notifications.Object, email.Object, NullLogger<RenewalReminders>.Instance);
        var today = new DateOnly(2026, 12, 2);

        (await reminders.RunAsync(today, default)).Should().Be(2);
        (await reminders.RunAsync(today, default)).Should().Be(0, "each reminder goes out once");
        (await reminders.RunAsync(today.AddDays(1), default)).Should().Be(1, "only the overdue one, again the next day");

        notifications.Verify(n => n.NotifyManyAsync(
            It.Is<IEnumerable<Guid>>(ids => ids.SequenceEqual(new[] { admin.Id })), NotificationKind.RenewalDue, "Renewal due",
            "Domain is due in 7 days, on 9 Dec 2026. Cost: ₹899.", NotificationTarget.Home, domain.Id, It.IsAny<CancellationToken>()), Times.Once);
        email.Verify(e => e.SendRenewalReminderAsync("admin@zuno.test", "Render", It.Is<string>(m => m.Contains("2 days ago")), null, It.IsAny<CancellationToken>()), Times.Once);
        email.Verify(e => e.SendRenewalReminderAsync("c@zuno.test", It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void Renewal_NeedsANameDateAndKnownRepeat()
    {
        var result = new CreateRenewalCommandValidator().TestValidate(new CreateRenewalCommand { Name = "", Repeat = "Weekly", Url = "ftp://x" });

        result.ShouldHaveValidationErrorFor(x => x.Name);
        result.ShouldHaveValidationErrorFor(x => x.RenewsOn);
        result.ShouldHaveValidationErrorFor(x => x.Repeat);
        result.ShouldHaveValidationErrorFor(x => x.Url);
    }

    // ---- Banner settings --------------------------------------------------------------------

    [Fact]
    public void BannerSettings_KeepSizesFileLimitsAndTypesInRange()
    {
        var command = new SaveBannerSettingsCommand
        {
            Plans = [new BannerPlanDto { Area = "Home", Days = 0, Price = -1m }],
            Rules = new BannerImageRulesDto { Width = 50, Height = 9000, MaxKb = 10, AllowedTypes = ["gif"], MaxLivePerArea = 0 },
        };

        var result = new SaveBannerSettingsCommandValidator().TestValidate(command);

        result.Errors.Select(e => e.ErrorMessage).Should().Contain(
        [
            "Area must be Service, Rent or Marketplace.",
            "Days must be from 1 to 365.",
            "Width must be from 100 to 4000 pixels.",
            "Height must be from 100 to 4000 pixels.",
            "Largest file must be from 20 KB to 5000 KB.",
            "Banners at once must be from 1 to 20.",
        ]);
        result.ShouldHaveValidationErrorFor(x => x.Rules.AllowedTypes);
    }

    [Fact]
    public void BannerSettings_TheStartingValuesAreValid()
    {
        var command = new SaveBannerSettingsCommand
        {
            Plans = [new BannerPlanDto { Area = "Service", Days = 7, Price = 199m }],
            Rules = new BannerImageRulesDto { Width = 1200, Height = 400, MaxKb = 300, AllowedTypes = ["jpg", ".PNG", "webp"], MaxLivePerArea = 5 },
        };

        new SaveBannerSettingsCommandValidator().TestValidate(command).ShouldNotHaveAnyValidationErrors();
    }

    // ---- Business list ----------------------------------------------------------------------

    private GetBusinessesForReviewQueryHandler BusinessList() => new(_db.Object, _clock.Object);

    [Theory]
    [InlineData("active", new[] { "Paid active", "Free active" })]
    [InlineData("inactive", new[] { "Gift inactive" })]
    [InlineData("paid", new[] { "Paid active", "Gift inactive" })]
    [InlineData("free", new[] { "Free active" })]
    [InlineData("pending", new[] { "Waiting" })]
    [InlineData("all", new[] { "Waiting", "Paid active", "Free active", "Gift inactive" })]
    public async Task BusinessList_FiltersByUseAndPlan(string status, string[] expected)
    {
        Business(VerificationStatus.Pending, name: "Waiting");
        Business(VerificationStatus.Verified, lastLogin: Now.AddDays(-2), runningPlan: 699m, name: "Paid active");
        Business(VerificationStatus.Verified, lastRefresh: Now.AddDays(-1), name: "Free active");
        Business(VerificationStatus.Verified, lastLogin: Now.AddDays(-50), runningPlan: 0m, name: "Gift inactive");

        var rows = await BusinessList().Handle(new GetBusinessesForReviewQuery(status), default);

        rows.Select(r => r.BusinessName).Should().BeEquivalentTo(expected);
    }

    [Fact]
    public async Task BusinessList_ShowsThePlanAndLastUse()
    {
        Business(VerificationStatus.Verified, lastLogin: Now.AddDays(-3), lastRefresh: Now.AddDays(-1), runningPlan: 0m, name: "Gift");

        var row = (await BusinessList().Handle(new GetBusinessesForReviewQuery(), default)).Single();

        row.PlanName.Should().Be("All 3");
        row.PlanPeriod.Should().Be("Monthly");
        row.PlanGivenFree.Should().BeTrue();
        row.PlanAreas.Should().Equal("Service", "Rent", "Marketplace");
        row.LastActiveAt.Should().Be(Now.AddDays(-1));
        row.IsActive.Should().BeTrue();
    }

    [Fact]
    public async Task BusinessList_SearchesNameAndMobile()
    {
        Business(VerificationStatus.Verified, name: "Kavya Events").User.PhoneNumber = "9447022311";
        Business(VerificationStatus.Verified, name: "Sree Rentals");

        (await BusinessList().Handle(new GetBusinessesForReviewQuery(Search: "kavya"), default)).Should().ContainSingle();
        (await BusinessList().Handle(new GetBusinessesForReviewQuery(Search: "94470"), default)).Single().BusinessName.Should().Be("Kavya Events");
    }
}
