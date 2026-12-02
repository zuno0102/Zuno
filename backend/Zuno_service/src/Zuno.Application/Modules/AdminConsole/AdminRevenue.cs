using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Zuno.Application.Common.Interfaces;
using Zuno.Domain.Enums;

namespace Zuno.Application.Modules.AdminConsole;

/// <summary>The kinds of thing Zuno sells to businesses, in the order the admin page lists them.</summary>
public static class RevenueTypes
{
    public const string MonthlyPlans = "Monthly plans";
    public const string YearlyPlans = "Yearly plans";
    public const string HiringPosts = "Hiring posts";
    public const string BannerPlans = "Banner plans";
    public const string AdPlans = "Ad plans";
    public const string FeaturedListing = "Featured listing";
    public const string VerifiedBadge = "Verified badge";

    public static readonly string[] All = [MonthlyPlans, YearlyPlans, HiringPosts, BannerPlans, AdPlans, FeaturedListing, VerifiedBadge];

    /// <summary>Types that can't be bought yet: shown with zeros so the page keeps one shape.</summary>
    public static readonly string[] NotOnSale = [BannerPlans, AdPlans, FeaturedListing, VerifiedBadge];
}

public static class RevenuePeriods
{
    public const string Today = "today";
    public const string Month = "month";
    public const string Year = "year";
    public const string All = "all";

    public static readonly string[] Names = [Today, Month, Year, All];
}

/// <summary>Money from what businesses bought in <see cref="Period"/>: today, month, year or all (India time).</summary>
public record AdminRevenueQuery(string Period = RevenuePeriods.Month) : IRequest<AdminRevenueDto>;

public class AdminRevenueQueryValidator : AbstractValidator<AdminRevenueQuery>
{
    public AdminRevenueQueryValidator() =>
        RuleFor(x => x.Period).Must(p => RevenuePeriods.Names.Contains(p?.ToLowerInvariant()))
            .WithMessage("Period must be today, month, year or all.");
}

/// <summary>Per month and type, for the graph: the last <see cref="Months"/> months including this one.</summary>
public record AdminRevenueByMonthQuery(int Months = 6) : IRequest<List<RevenueMonthDto>>;

public class AdminRevenueByMonthQueryValidator : AbstractValidator<AdminRevenueByMonthQuery>
{
    public AdminRevenueByMonthQueryValidator() => RuleFor(x => x.Months).InclusiveBetween(1, 24);
}

public class AdminRevenueDto
{
    public string Period { get; set; } = RevenuePeriods.Month;

    /// <summary>Where the period starts (UTC); null for all time.</summary>
    public DateTimeOffset? From { get; set; }

    public List<RevenueRowDto> Rows { get; set; } = [];

    public RevenueRowDto Total { get; set; } = new() { Type = "Total", OnSale = true };
}

/// <summary>One kind of sale. Amounts are in rupees; <see cref="Net"/> is what Zuno keeps.</summary>
public class RevenueRowDto
{
    public string Type { get; set; } = string.Empty;

    public bool OnSale { get; set; }

    public int Sales { get; set; }

    public decimal Website { get; set; }

    public decimal GooglePlay { get; set; }

    public decimal AppStore { get; set; }

    /// <summary>Google's and Apple's cut. Razorpay's fee isn't known to the server, so it isn't taken off.</summary>
    public decimal StoreFees { get; set; }

    /// <summary>Of the period's sales, those a store refunded, at their price. They count nothing towards <see cref="Net"/>.</summary>
    public decimal Refunds { get; set; }

    public decimal Net { get; set; }
}

public class RevenueMonthDto
{
    /// <summary>"2026-12".</summary>
    public string Month { get; set; } = string.Empty;

    /// <summary>Net per type, in <see cref="RevenueTypes.All"/> order.</summary>
    public Dictionary<string, decimal> Net { get; set; } = [];

    public decimal Total { get; set; }
}

/// <summary>A sale as the revenue counts it: when, what, where it was paid, the price, and any refund.</summary>
public record RevenueSale(DateTimeOffset At, string Type, PaymentChannel Channel, decimal Price, DateTimeOffset? RefundedAt);

/// <summary>
/// Reads every sale once and adds it up. Plans: each paid purchase (free gifts left out) at the price
/// copied when it was bought. Hiring posts: each paid post's fee times the times it was paid, dated when
/// the post first went live, because a post keeps no history of its individual payments.
/// </summary>
public class RevenueLedger(IApplicationDbContext dbContext)
{
    /// <summary>Google's and Apple's cut for a small business (both programmes).</summary>
    public const decimal StoreFeeRate = 0.15m;

    public async Task<List<RevenueSale>> SalesAsync(DateTimeOffset? from, CancellationToken cancellationToken)
    {
        var refunds = await dbContext.StorePurchases
            .AsNoTracking()
            .Where(p => p.RefundedAt != null)
            .Select(p => new { p.TargetId, p.Kind, p.RefundedAt })
            .ToListAsync(cancellationToken);
        var refundedPlans = refunds.Where(r => r.Kind == StorePurchaseKind.Plan)
            .GroupBy(r => r.TargetId).ToDictionary(g => g.Key, g => g.Max(r => r.RefundedAt));

        var plans = await dbContext.BusinessSubscriptions
            .AsNoTracking()
            .Where(s => s.PaidAt != null && s.Amount > 0 && (from == null || s.PaidAt >= from))
            .Select(s => new { s.Id, PaidAt = s.PaidAt!.Value, s.Amount, s.PaymentChannel, s.Plan.Period })
            .ToListAsync(cancellationToken);

        var posts = await dbContext.Vacancies
            .AsNoTracking()
            .Where(v => v.PaidCount > 0 && v.FeeAmount > 0 && v.PublishedAt != null && (from == null || v.PublishedAt >= from))
            .Select(v => new { PublishedAt = v.PublishedAt!.Value, Fee = v.FeeAmount!.Value, v.PaidCount, v.LastPaymentChannel })
            .ToListAsync(cancellationToken);

        var sales = plans.Select(p => new RevenueSale(
            p.PaidAt,
            p.Period == PlanPeriod.Annual ? RevenueTypes.YearlyPlans : RevenueTypes.MonthlyPlans,
            p.PaymentChannel,
            p.Amount,
            refundedPlans.GetValueOrDefault(p.Id))).ToList();
        sales.AddRange(posts.SelectMany(p => Enumerable.Repeat(
            new RevenueSale(p.PublishedAt, RevenueTypes.HiringPosts, p.LastPaymentChannel, p.Fee, null), p.PaidCount)));
        return sales;
    }

    public static decimal FeeOf(RevenueSale sale) =>
        sale.Channel == PaymentChannel.Razorpay ? 0m : Math.Round(sale.Price * StoreFeeRate, 2);

    /// <summary>What Zuno keeps from a sale: nothing once the store refunded it.</summary>
    public static decimal NetOf(RevenueSale sale) => sale.RefundedAt is null ? sale.Price - FeeOf(sale) : 0m;

    public static List<RevenueRowDto> Rows(IEnumerable<RevenueSale> sales)
    {
        var byType = sales.GroupBy(s => s.Type).ToDictionary(g => g.Key, g => g.ToList());
        return RevenueTypes.All.Select(type =>
        {
            var list = byType.GetValueOrDefault(type) ?? [];
            return new RevenueRowDto
            {
                Type = type,
                OnSale = !RevenueTypes.NotOnSale.Contains(type),
                Sales = list.Count,
                Website = list.Where(s => s.Channel == PaymentChannel.Razorpay).Sum(s => s.Price),
                GooglePlay = list.Where(s => s.Channel == PaymentChannel.GooglePlay).Sum(s => s.Price),
                AppStore = list.Where(s => s.Channel == PaymentChannel.AppStore).Sum(s => s.Price),
                StoreFees = list.Where(s => s.RefundedAt is null).Sum(FeeOf),
                Refunds = list.Where(s => s.RefundedAt is not null).Sum(s => s.Price),
                Net = list.Sum(NetOf),
            };
        }).ToList();
    }

    public static RevenueRowDto Total(List<RevenueRowDto> rows) => new()
    {
        Type = "Total",
        OnSale = true,
        Sales = rows.Sum(r => r.Sales),
        Website = rows.Sum(r => r.Website),
        GooglePlay = rows.Sum(r => r.GooglePlay),
        AppStore = rows.Sum(r => r.AppStore),
        StoreFees = rows.Sum(r => r.StoreFees),
        Refunds = rows.Sum(r => r.Refunds),
        Net = rows.Sum(r => r.Net),
    };
}

public class AdminRevenueHandlers(RevenueLedger ledger, IDateTimeProvider clock) :
    IRequestHandler<AdminRevenueQuery, AdminRevenueDto>,
    IRequestHandler<AdminRevenueByMonthQuery, List<RevenueMonthDto>>
{
    public async Task<AdminRevenueDto> Handle(AdminRevenueQuery request, CancellationToken cancellationToken)
    {
        var period = request.Period.ToLowerInvariant();
        var today = IndiaTime.Today(clock.UtcNow);
        DateTimeOffset? from = period switch
        {
            RevenuePeriods.Today => IndiaTime.StartOf(today),
            RevenuePeriods.Month => IndiaTime.StartOf(new DateOnly(today.Year, today.Month, 1)),
            RevenuePeriods.Year => IndiaTime.StartOf(new DateOnly(today.Year, 1, 1)),
            _ => null,
        };

        var rows = RevenueLedger.Rows(await ledger.SalesAsync(from, cancellationToken));
        return new AdminRevenueDto { Period = period, From = from, Rows = rows, Total = RevenueLedger.Total(rows) };
    }

    public async Task<List<RevenueMonthDto>> Handle(AdminRevenueByMonthQuery request, CancellationToken cancellationToken)
    {
        var today = IndiaTime.Today(clock.UtcNow);
        var first = new DateOnly(today.Year, today.Month, 1).AddMonths(-(request.Months - 1));
        var sales = await ledger.SalesAsync(IndiaTime.StartOf(first), cancellationToken);

        return Enumerable.Range(0, request.Months).Select(i =>
        {
            var month = first.AddMonths(i);
            var start = IndiaTime.StartOf(month);
            var end = IndiaTime.StartOf(month.AddMonths(1));
            var inMonth = sales.Where(s => s.At >= start && s.At < end).ToList();
            var net = RevenueTypes.All.ToDictionary(t => t, t => inMonth.Where(s => s.Type == t).Sum(RevenueLedger.NetOf));
            return new RevenueMonthDto { Month = $"{month:yyyy-MM}", Net = net, Total = net.Values.Sum() };
        }).ToList();
    }
}
