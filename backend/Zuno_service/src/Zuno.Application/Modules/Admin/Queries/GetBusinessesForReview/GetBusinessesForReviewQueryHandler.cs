using MediatR;
using Microsoft.EntityFrameworkCore;
using Zuno.Application.Common.Interfaces;
using Zuno.Application.Modules.Admin.DTOs;
using Zuno.Application.Modules.AdminConsole;
using Zuno.Domain.Enums;

namespace Zuno.Application.Modules.Admin.Queries.GetBusinessesForReview;

public class GetBusinessesForReviewQueryHandler(IApplicationDbContext dbContext, IDateTimeProvider clock)
    : IRequestHandler<GetBusinessesForReviewQuery, List<BusinessReviewDto>>
{
    public async Task<List<BusinessReviewDto>> Handle(
        GetBusinessesForReviewQuery request,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var filter = request.Status?.Trim().ToLowerInvariant();

        var query = dbContext.BusinessOwnerProfiles
            .Include(p => p.User)
            .Include(p => p.BusinessAddress)
            .Include(p => p.Services)
            .AsQueryable();

        if (Enum.TryParse<VerificationStatus>(request.Status, ignoreCase: true, out var status))
        {
            query = query.Where(p => p.VerificationStatus == status);
        }
        else if (filter is BusinessListFilters.Active or BusinessListFilters.Inactive or BusinessListFilters.Paid or BusinessListFilters.Free)
        {
            // Use and plan are judged for approved businesses only.
            query = query.Where(p => p.VerificationStatus == VerificationStatus.Verified);
        }

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim().ToLower();
            query = query.Where(p =>
                p.BusinessName.ToLower().Contains(term)
                || (p.User.FirstName + " " + p.User.LastName).ToLower().Contains(term)
                || (p.User.Email != null && p.User.Email.ToLower().Contains(term))
                || (p.User.PhoneNumber != null && p.User.PhoneNumber.Contains(term)));
        }

        var profiles = await query
            // Oldest first: someone who registered a week ago has been invisible the longest.
            .OrderBy(p => p.CreatedDate)
            .ToListAsync(cancellationToken);

        var ownerIds = profiles.Select(p => p.UserId).ToList();

        // When each owner last opened the app: the app refreshes its session on every open.
        var lastRefresh = (await dbContext.RefreshTokens
                .AsNoTracking()
                .Where(t => ownerIds.Contains(t.UserId))
                .Select(t => new { t.UserId, t.CreatedDate })
                .ToListAsync(cancellationToken))
            .GroupBy(t => t.UserId)
            .ToDictionary(g => g.Key, g => g.Max(t => t.CreatedDate));

        // The paid plan running now for each owner, the one ending last when there are two.
        var running = (await dbContext.BusinessSubscriptions
                .AsNoTracking()
                .Where(s => ownerIds.Contains(s.OwnerUserId) && s.State == SubscriptionStatus.Active && s.StartsAt <= now && s.EndsAt > now)
                .Select(s => new { s.OwnerUserId, s.PlanName, s.Plan.Period, s.EndsAt, s.Amount, s.IncludesService, s.IncludesRent, s.IncludesMarketplace })
                .ToListAsync(cancellationToken))
            .GroupBy(s => s.OwnerUserId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(s => s.EndsAt).First());

        var activeSince = now.AddDays(-AdminActivity.ActiveDays);
        var rows = profiles.Select(p =>
        {
            var dto = p.ToReviewDto();
            dto.LastActiveAt = AdminOverviewQueryHandler.Later(p.User?.LastLoginDate, lastRefresh.TryGetValue(p.UserId, out var refreshed) ? refreshed : null);
            dto.IsActive = p.VerificationStatus == VerificationStatus.Verified && dto.LastActiveAt >= activeSince;
            if (running.TryGetValue(p.UserId, out var plan))
            {
                dto.PlanName = plan.PlanName;
                dto.PlanPeriod = plan.Period.ToString();
                dto.PlanEndsAt = plan.EndsAt;
                dto.PlanGivenFree = plan.Amount == 0m;
                dto.PlanAreas = Areas(plan.IncludesService, plan.IncludesRent, plan.IncludesMarketplace);
            }

            return dto;
        });

        return filter switch
        {
            BusinessListFilters.Active => rows.Where(r => r.IsActive).ToList(),
            BusinessListFilters.Inactive => rows.Where(r => !r.IsActive).ToList(),
            BusinessListFilters.Paid => rows.Where(r => r.PlanName is not null).ToList(),
            BusinessListFilters.Free => rows.Where(r => r.PlanName is null).ToList(),
            _ => rows.ToList(),
        };
    }

    private static List<string> Areas(bool service, bool rent, bool marketplace)
    {
        var areas = new List<string>();
        if (service)
        {
            areas.Add(nameof(ListingArea.Service));
        }

        if (rent)
        {
            areas.Add(nameof(ListingArea.Rent));
        }

        if (marketplace)
        {
            areas.Add(nameof(ListingArea.Marketplace));
        }

        return areas;
    }
}
