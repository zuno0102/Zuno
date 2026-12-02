using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Zuno.Application.Common.Interfaces;
using Zuno.Domain.Entities;
using Zuno.Domain.Enums;
using Zuno.Domain.Exceptions;

namespace Zuno.Application.Modules.Moderation;

/// <summary>A reason somebody can pick, with the words the app shows for it.</summary>
public record ReportReasonDto(string Code, string Label);

/// <summary>The reasons, in the order the report sheet lists them. One list, so the app and admin agree.</summary>
public static class ReportReasons
{
    public static readonly IReadOnlyList<ReportReasonDto> All =
    [
        new(nameof(ReportReason.Spam), "Spam"),
        new(nameof(ReportReason.ScamOrFraud), "Scam or fraud"),
        new(nameof(ReportReason.OffensiveOrAbusive), "Offensive or abusive"),
        new(nameof(ReportReason.Misleading), "Wrong category or misleading"),
        new(nameof(ReportReason.ProhibitedItem), "Prohibited item"),
        new(nameof(ReportReason.Other), "Other"),
    ];

    public static string LabelOf(ReportReason reason) =>
        All.FirstOrDefault(r => r.Code == reason.ToString())?.Label ?? reason.ToString();
}

public static class ReportMessages
{
    public const string Thanks = "Thanks. We'll review this within 24 hours.";

    public const string AlreadyReported = "You already reported this.";

    public const string TooMany = "You've sent a lot of reports today. Try again tomorrow, or write to us from Help.";

    public const string Self = "You can't report your own content.";
}

public class GetReportReasonsQuery : IRequest<IReadOnlyList<ReportReasonDto>>;

/// <summary>Flags one piece of content, in any of the three areas, for the Super Admin.</summary>
public class SubmitReportCommand : IRequest<ReportSubmittedDto>
{
    public string Area { get; set; } = string.Empty;

    public string ContentType { get; set; } = string.Empty;

    public Guid ContentId { get; set; }

    /// <summary>Who wrote or owns it, when the app knows.</summary>
    public Guid? ReportedUserId { get; set; }

    public string Reason { get; set; } = string.Empty;

    public string? Details { get; set; }
}

public record ReportSubmittedDto(Guid Id, string Message);

public class SubmitReportCommandValidator : AbstractValidator<SubmitReportCommand>
{
    public SubmitReportCommandValidator()
    {
        RuleFor(x => x.Area).Must(a => Enum.TryParse<ListingArea>(a, ignoreCase: true, out _)).WithMessage("Unknown area.");
        RuleFor(x => x.ContentType).Must(t => Enum.TryParse<ReportContentType>(t, ignoreCase: true, out _)).WithMessage("Unknown content type.");
        RuleFor(x => x.ContentId).NotEmpty().WithMessage("Say what you are reporting.");
        RuleFor(x => x.Reason).Must(r => Enum.TryParse<ReportReason>(r, ignoreCase: true, out _)).WithMessage("Choose a reason.");
        RuleFor(x => x.Details).MaximumLength(ContentReportFields.DetailsMaxLength)
            .WithMessage($"Keep the details under {ContentReportFields.DetailsMaxLength} characters.");
    }
}

public class ContentReportHandlers(
    ICurrentUserService currentUser,
    IApplicationDbContext dbContext,
    IDateTimeProvider clock) :
    IRequestHandler<GetReportReasonsQuery, IReadOnlyList<ReportReasonDto>>,
    IRequestHandler<SubmitReportCommand, ReportSubmittedDto>
{
    /// <summary>Reports one person can send in a day: plenty for real problems, too few to flood the list.</summary>
    public const int MaxPerDay = 20;

    public Task<IReadOnlyList<ReportReasonDto>> Handle(GetReportReasonsQuery request, CancellationToken cancellationToken) =>
        Task.FromResult(ReportReasons.All);

    public async Task<ReportSubmittedDto> Handle(SubmitReportCommand request, CancellationToken cancellationToken)
    {
        var reporterId = currentUser.UserId ?? throw new UnauthorizedAccessException("User is not authenticated.");
        var area = Enum.Parse<ListingArea>(request.Area, ignoreCase: true);
        var type = Enum.Parse<ReportContentType>(request.ContentType, ignoreCase: true);
        var reason = Enum.Parse<ReportReason>(request.Reason, ignoreCase: true);
        var now = clock.UtcNow;

        if (request.ReportedUserId == reporterId)
        {
            throw new DomainException(ReportMessages.Self);
        }

        var already = await dbContext.ContentReports.AnyAsync(
            r => r.ReporterUserId == reporterId && r.Area == area && r.ContentType == type && r.ContentId == request.ContentId,
            cancellationToken);
        if (already)
        {
            throw new DomainException(ReportMessages.AlreadyReported);
        }

        var since = now.AddDays(-1);
        var today = await dbContext.ContentReports.CountAsync(
            r => r.ReporterUserId == reporterId && r.CreatedAt > since, cancellationToken);
        if (today >= MaxPerDay)
        {
            throw new DomainException(ReportMessages.TooMany);
        }

        var report = new ContentReport
        {
            ReporterUserId = reporterId,
            Area = area,
            ContentType = type,
            ContentId = request.ContentId,
            ReportedUserId = request.ReportedUserId,
            Reason = reason,
            Details = string.IsNullOrWhiteSpace(request.Details) ? null : request.Details.Trim(),
            CreatedAt = now,
        };
        dbContext.ContentReports.Add(report);

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // The same report sent twice at once: the second loses to the unique index.
            throw new DomainException(ReportMessages.AlreadyReported);
        }

        return new ReportSubmittedDto(report.Id, ReportMessages.Thanks);
    }
}
