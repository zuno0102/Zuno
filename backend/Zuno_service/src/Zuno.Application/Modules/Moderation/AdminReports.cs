using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Zuno.Application.Common.Interfaces;
using Zuno.Domain.Entities;
using Zuno.Domain.Enums;
using Zuno.Domain.Exceptions;

namespace Zuno.Application.Modules.Moderation;

/// <summary>One report as the Super Admin sees it, with what was reported in words where Service can read it.</summary>
public record AdminReportDto(
    Guid Id,
    string Area,
    string ContentType,
    Guid ContentId,
    string? ContentSummary,
    Guid? ReportedUserId,
    string? ReportedUserName,
    string ReporterName,
    string Reason,
    string? Details,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ResolvedAt,
    string? ResolutionNote,
    int ReportsOnSameContent);

public record GetAdminReportsQuery(string? Status) : IRequest<IReadOnlyList<AdminReportDto>>;

/// <summary>Dismiss (leave it up) or TakeDown (remove it) — and every open report on the same thing with it.</summary>
public class ResolveReportCommand : IRequest<AdminReportDto>
{
    public Guid Id { get; set; }

    public string Action { get; set; } = string.Empty;

    public string? Note { get; set; }
}

public static class ReportActions
{
    public const string Dismiss = "Dismiss";

    public const string TakeDown = "TakeDown";
}

public class ResolveReportCommandValidator : AbstractValidator<ResolveReportCommand>
{
    public ResolveReportCommandValidator()
    {
        RuleFor(x => x.Action).Must(a => a is ReportActions.Dismiss or ReportActions.TakeDown)
            .WithMessage("Choose Dismiss or Take down.");
        RuleFor(x => x.Note).MaximumLength(ContentReportFields.ResolutionNoteMaxLength);
    }
}

public class AdminReportHandlers(
    ICurrentUserService currentUser,
    IApplicationDbContext dbContext,
    IDateTimeProvider clock,
    IAreaListings areaListings,
    IBusinessReputationService reputation,
    ILogger<AdminReportHandlers> logger) :
    IRequestHandler<GetAdminReportsQuery, IReadOnlyList<AdminReportDto>>,
    IRequestHandler<ResolveReportCommand, AdminReportDto>
{
    private const int ListSize = 200;

    public async Task<IReadOnlyList<AdminReportDto>> Handle(GetAdminReportsQuery request, CancellationToken cancellationToken)
    {
        var query = dbContext.ContentReports.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(request.Status) && Enum.TryParse<ReportStatus>(request.Status, true, out var status))
        {
            query = query.Where(r => r.Status == status);
        }

        var reports = await query.OrderByDescending(r => r.CreatedAt).Take(ListSize).ToListAsync(cancellationToken);
        return await DescribeAsync(reports, cancellationToken);
    }

    public async Task<AdminReportDto> Handle(ResolveReportCommand request, CancellationToken cancellationToken)
    {
        var adminId = currentUser.UserId ?? throw new UnauthorizedAccessException("User is not authenticated.");
        var report = await dbContext.ContentReports.FirstOrDefaultAsync(r => r.Id == request.Id, cancellationToken)
            ?? throw new EntityNotFoundException(nameof(ContentReport), request.Id);

        var outcome = request.Action == ReportActions.Dismiss
            ? ReportStatus.Dismissed
            : await TakeDownAsync(report, cancellationToken);

        // Every open report on the same thing is settled with it, so the list doesn't ask twice.
        var same = await dbContext.ContentReports
            .Where(r => r.Status == ReportStatus.Open && r.Area == report.Area && r.ContentType == report.ContentType && r.ContentId == report.ContentId)
            .ToListAsync(cancellationToken);
        if (!same.Contains(report))
        {
            same.Add(report);
        }

        var now = clock.UtcNow;
        var note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
        foreach (var r in same)
        {
            r.Status = outcome;
            r.ResolvedAt = now;
            r.ResolvedByUserId = adminId;
            r.ResolutionNote = note ?? (outcome == ReportStatus.NeedsManualRemoval
                ? "Couldn't be removed automatically: remove it by hand in its area."
                : null);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await RecalculateIfReviewAsync(report, cancellationToken);

        return (await DescribeAsync([report], cancellationToken))[0];
    }

    /// <summary>Hides the content where Zuno can; says so where it can't.</summary>
    private async Task<ReportStatus> TakeDownAsync(ContentReport report, CancellationToken cancellationToken)
    {
        if (report.Area == ListingArea.Service)
        {
            switch (report.ContentType)
            {
                case ReportContentType.Review:
                    var rating = await dbContext.Ratings.FirstOrDefaultAsync(r => r.Id == report.ContentId, cancellationToken);
                    if (rating is null)
                    {
                        return ReportStatus.ActionTaken;
                    }

                    // Soft-deleted: gone from every list and from the business's average.
                    rating.IsDeleted = true;
                    return ReportStatus.ActionTaken;

                case ReportContentType.Message:
                    var bookingMessage = await dbContext.BookingMessages.FirstOrDefaultAsync(m => m.Id == report.ContentId, cancellationToken);
                    if (bookingMessage is not null)
                    {
                        bookingMessage.IsDeleted = true;
                        return ReportStatus.ActionTaken;
                    }

                    var workMessage = await dbContext.WorkMessages.FirstOrDefaultAsync(m => m.Id == report.ContentId, cancellationToken);
                    if (workMessage is not null)
                    {
                        workMessage.IsDeleted = true;
                    }

                    return ReportStatus.ActionTaken;

                case ReportContentType.Service:
                    var service = await dbContext.BusinessServices.FirstOrDefaultAsync(s => s.Id == report.ContentId, cancellationToken);
                    if (service is not null)
                    {
                        service.IsActive = false;
                    }

                    return ReportStatus.ActionTaken;

                case ReportContentType.BusinessProfile:
                case ReportContentType.User:
                    // The whole business offline: every service it offers. Suspending the account itself
                    // is a step the admin takes on purpose, from the business list.
                    var ownerId = report.ReportedUserId;
                    var services = await dbContext.BusinessServices
                        .Where(s => s.IsActive && (s.BusinessOwnerProfile.Id == report.ContentId
                            || (ownerId != null && s.BusinessOwnerProfile.UserId == ownerId)))
                        .ToListAsync(cancellationToken);
                    services.ForEach(s => s.IsActive = false);
                    return ReportStatus.ActionTaken;
            }

            return ReportStatus.NeedsManualRemoval;
        }

        // Rent items and Marketplace posts are paused through the area's own internal endpoint, the
        // same one a plan uses. Anything else there (a review, a message) is removed by hand.
        if (report.ContentType is ReportContentType.RentItem or ReportContentType.Post && report.ReportedUserId is { } owner)
        {
            try
            {
                await areaListings.PauseAsync(report.Area, owner, [report.ContentId], cancellationToken);
                return ReportStatus.ActionTaken;
            }
            catch (AreaUnavailableException exception)
            {
                logger.LogWarning(exception, "Reported {Area} listing {ListingId} could not be paused.", report.Area, report.ContentId);
            }
        }

        return ReportStatus.NeedsManualRemoval;
    }

    private async Task RecalculateIfReviewAsync(ContentReport report, CancellationToken cancellationToken)
    {
        if (report.Area != ListingArea.Service || report.ContentType != ReportContentType.Review)
        {
            return;
        }

        var rating = await dbContext.Ratings.IgnoreQueryFilters()
            .Where(r => r.Id == report.ContentId)
            .Select(r => new { r.BusinessOwnerProfileId, r.BusinessServiceId })
            .FirstOrDefaultAsync(cancellationToken);
        if (rating is null)
        {
            return;
        }

        await reputation.RecalculateAndSaveAsync(rating.BusinessOwnerProfileId, cancellationToken);
        if (rating.BusinessServiceId is { } serviceId)
        {
            await reputation.RecalculateServiceRatingAsync(serviceId, cancellationToken);
        }
    }

    private async Task<IReadOnlyList<AdminReportDto>> DescribeAsync(IReadOnlyList<ContentReport> reports, CancellationToken cancellationToken)
    {
        var userIds = reports.Select(r => r.ReporterUserId)
            .Concat(reports.Where(r => r.ReportedUserId != null).Select(r => r.ReportedUserId!.Value))
            .Distinct()
            .ToList();
        var names = await dbContext.Users.IgnoreQueryFilters()
            .Where(u => userIds.Contains(u.Id))
            .Select(u => new { u.Id, Name = u.FirstName + " " + u.LastName })
            .ToDictionaryAsync(u => u.Id, u => u.Name.Trim(), cancellationToken);

        var keys = reports.Select(r => new { r.Area, r.ContentType, r.ContentId }).Distinct().ToList();
        var contentIds = keys.Select(k => k.ContentId).ToList();
        var counts = await dbContext.ContentReports
            .Where(r => contentIds.Contains(r.ContentId))
            .GroupBy(r => new { r.Area, r.ContentType, r.ContentId })
            .Select(g => new { g.Key.Area, g.Key.ContentType, g.Key.ContentId, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var summaries = await SummariesAsync(reports, cancellationToken);

        return reports.Select(r => new AdminReportDto(
            r.Id,
            r.Area.ToString(),
            r.ContentType.ToString(),
            r.ContentId,
            summaries.GetValueOrDefault(r.ContentId),
            r.ReportedUserId,
            r.ReportedUserId is { } reported ? names.GetValueOrDefault(reported) : null,
            names.GetValueOrDefault(r.ReporterUserId) ?? "Unknown",
            ReportReasons.LabelOf(r.Reason),
            r.Details,
            r.Status.ToString(),
            r.CreatedAt,
            r.ResolvedAt,
            r.ResolutionNote,
            counts.FirstOrDefault(c => c.Area == r.Area && c.ContentType == r.ContentType && c.ContentId == r.ContentId)?.Count ?? 1))
            .ToList();
    }

    /// <summary>The reported words or name, for Service content (the other areas live in their own databases).</summary>
    private async Task<Dictionary<Guid, string>> SummariesAsync(IReadOnlyList<ContentReport> reports, CancellationToken cancellationToken)
    {
        var service = reports.Where(r => r.Area == ListingArea.Service).ToList();
        var ids = service.Select(r => r.ContentId).Distinct().ToList();
        var result = new Dictionary<Guid, string>();
        if (ids.Count == 0)
        {
            return result;
        }

        foreach (var x in await dbContext.Ratings.IgnoreQueryFilters().Where(r => ids.Contains(r.Id))
                     .Select(r => new { r.Id, r.Score, r.Comment }).ToListAsync(cancellationToken))
        {
            result[x.Id] = $"{x.Score}★ {x.Comment}".Trim();
        }

        foreach (var x in await dbContext.BookingMessages.IgnoreQueryFilters().Where(m => ids.Contains(m.Id))
                     .Select(m => new { m.Id, m.Body }).ToListAsync(cancellationToken))
        {
            result[x.Id] = x.Body;
        }

        foreach (var x in await dbContext.WorkMessages.IgnoreQueryFilters().Where(m => ids.Contains(m.Id))
                     .Select(m => new { m.Id, m.Body }).ToListAsync(cancellationToken))
        {
            result[x.Id] = x.Body;
        }

        foreach (var x in await dbContext.BusinessServices.IgnoreQueryFilters().Where(s => ids.Contains(s.Id))
                     .Select(s => new { s.Id, s.Name }).ToListAsync(cancellationToken))
        {
            result[x.Id] = x.Name;
        }

        foreach (var x in await dbContext.BusinessOwnerProfiles.IgnoreQueryFilters().Where(b => ids.Contains(b.Id))
                     .Select(b => new { b.Id, b.BusinessName }).ToListAsync(cancellationToken))
        {
            result[x.Id] = x.BusinessName;
        }

        return result;
    }
}
