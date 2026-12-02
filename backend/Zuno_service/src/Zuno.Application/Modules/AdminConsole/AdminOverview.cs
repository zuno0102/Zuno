using MediatR;
using Microsoft.EntityFrameworkCore;
using Zuno.Application.Common.Interfaces;
using Zuno.Domain.Entities;
using Zuno.Domain.Enums;

namespace Zuno.Application.Modules.AdminConsole;

/// <summary>India time for the Super Admin's day, month and year: Zuno's users and its owner are all there.</summary>
public static class IndiaTime
{
    public static readonly TimeSpan Offset = TimeSpan.FromMinutes(330);

    public static DateOnly Today(DateTimeOffset now) => DateOnly.FromDateTime(now.ToOffset(Offset).Date);

    /// <summary>Midnight in India at the start of <paramref name="day"/>, as a UTC instant (Postgres compares UTC only).</summary>
    public static DateTimeOffset StartOf(DateOnly day) =>
        new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), Offset).ToUniversalTime();
}

/// <summary>What "active" means on the admin console, in one place so every count agrees.</summary>
public static class AdminActivity
{
    /// <summary>A business counts as active when its owner used the app within this many days.</summary>
    public const int ActiveDays = 30;
}

public record AdminOverviewQuery : IRequest<AdminOverviewDto>;

public class AdminOverviewDto
{
    public BusinessCountsDto Businesses { get; set; } = new();

    public PeopleCountDto Customers { get; set; } = new();

    public PeopleCountDto Workers { get; set; } = new();

    public AttentionDto Attention { get; set; } = new();
}

public class BusinessCountsDto
{
    /// <summary>Every business account, in any state.</summary>
    public int Total { get; set; }

    public int WaitingApproval { get; set; }

    public int Rejected { get; set; }

    /// <summary>Approved, and the owner used the app in the last 30 days.</summary>
    public int Active { get; set; }

    /// <summary>Approved, and no use of the app for 30 days.</summary>
    public int Inactive { get; set; }

    /// <summary>Approved, with a paid plan running now (one the Super Admin gave free included).</summary>
    public int OnPaidPlan { get; set; }

    /// <summary>Of <see cref="OnPaidPlan"/>, those whose running plan was given free.</summary>
    public int GivenFree { get; set; }

    /// <summary>Approved, on the free Basic plan.</summary>
    public int OnFreePlan { get; set; }
}

public class PeopleCountDto
{
    public int Total { get; set; }

    public int NewThisWeek { get; set; }
}

public class AttentionDto
{
    public int WaitingApproval { get; set; }

    public int OpenReports { get; set; }

    /// <summary>When the oldest open report came in; null with none open.</summary>
    public DateTimeOffset? OldestOpenReportAt { get; set; }

    /// <summary>Banners businesses uploaded that wait for review. Always 0 until banner self-service exists.</summary>
    public int BannersWaitingReview { get; set; }

    /// <summary>Renewals due within 30 days (or overdue), soonest first.</summary>
    public List<RenewalDueDto> RenewalsDue { get; set; } = [];
}

public class RenewalDueDto
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public DateOnly RenewsOn { get; set; }

    /// <summary>Days from today in India; negative when overdue.</summary>
    public int DaysLeft { get; set; }
}

public class AdminOverviewQueryHandler(IApplicationDbContext dbContext, IDateTimeProvider clock)
    : IRequestHandler<AdminOverviewQuery, AdminOverviewDto>
{
    public const int RenewalWindowDays = 30;

    public async Task<AdminOverviewDto> Handle(AdminOverviewQuery request, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var activeSince = now.AddDays(-AdminActivity.ActiveDays);
        var weekAgo = now.AddDays(-7);

        // One row per business: its state, whether a paid plan runs now, and when the owner last used
        // the app (the later of the last sign-in and the last session refresh, which the app does on
        // every open).
        var businesses = await dbContext.BusinessOwnerProfiles
            .AsNoTracking()
            .Select(b => new
            {
                b.VerificationStatus,
                Running = dbContext.BusinessSubscriptions
                    .Where(s => s.OwnerUserId == b.UserId && s.State == SubscriptionStatus.Active && s.StartsAt <= now && s.EndsAt > now)
                    .Select(s => (decimal?)s.Amount)
                    .Max(),
                LastLogin = b.User.LastLoginDate,
                LastRefresh = b.User.RefreshTokens.Max(t => (DateTimeOffset?)t.CreatedDate),
            })
            .ToListAsync(cancellationToken);

        var counts = new BusinessCountsDto { Total = businesses.Count };
        foreach (var b in businesses)
        {
            switch (b.VerificationStatus)
            {
                case VerificationStatus.Pending:
                    counts.WaitingApproval++;
                    continue;
                case VerificationStatus.Rejected:
                    counts.Rejected++;
                    continue;
            }

            var lastActive = Later(b.LastLogin, b.LastRefresh);
            if (lastActive >= activeSince)
            {
                counts.Active++;
            }
            else
            {
                counts.Inactive++;
            }

            if (b.Running is { } amount)
            {
                counts.OnPaidPlan++;
                if (amount == 0m)
                {
                    counts.GivenFree++;
                }
            }
            else
            {
                counts.OnFreePlan++;
            }
        }

        var overview = new AdminOverviewDto
        {
            Businesses = counts,
            Customers = await PeopleAsync(nameof(UserRoleType.Customer), weekAgo, cancellationToken),
            Workers = await PeopleAsync(nameof(UserRoleType.Worker), weekAgo, cancellationToken),
        };

        var openReports = dbContext.ContentReports.Where(r => r.Status == ReportStatus.Open);
        var today = IndiaTime.Today(now);
        var horizon = today.AddDays(RenewalWindowDays);
        overview.Attention = new AttentionDto
        {
            WaitingApproval = counts.WaitingApproval,
            OpenReports = await openReports.CountAsync(cancellationToken),
            OldestOpenReportAt = await openReports.Select(r => (DateTimeOffset?)r.CreatedAt).MinAsync(cancellationToken),
            BannersWaitingReview = 0,
            RenewalsDue = (await dbContext.RenewalItems
                    .AsNoTracking()
                    .Where(r => !r.IsArchived && r.RenewsOn <= horizon)
                    .OrderBy(r => r.RenewsOn)
                    .Select(r => new { r.Id, r.Name, r.RenewsOn })
                    .ToListAsync(cancellationToken))
                .Select(r => new RenewalDueDto { Id = r.Id, Name = r.Name, RenewsOn = r.RenewsOn, DaysLeft = r.RenewsOn.DayNumber - today.DayNumber })
                .ToList(),
        };
        return overview;
    }

    private async Task<PeopleCountDto> PeopleAsync(string role, DateTimeOffset weekAgo, CancellationToken cancellationToken)
    {
        // Deleted accounts are kept (anonymised and switched off) for the records: not counted.
        var people = dbContext.Users.Where(u => u.Role.Name == role && u.IsActive);
        return new PeopleCountDto
        {
            Total = await people.CountAsync(cancellationToken),
            NewThisWeek = await people.CountAsync(u => u.CreatedDate >= weekAgo, cancellationToken),
        };
    }

    public static DateTimeOffset? Later(DateTimeOffset? a, DateTimeOffset? b) =>
        a is null ? b : b is null ? a : (a > b ? a : b);
}
