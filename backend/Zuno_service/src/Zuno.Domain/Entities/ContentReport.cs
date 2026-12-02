using Zuno.Domain.Enums;

namespace Zuno.Domain.Entities;

/// <summary>
/// Somebody flagged a piece of content (a post, review, message, profile, service or rent item) as
/// objectionable. Kept in the Service database for all three areas, so the Super Admin works one list.
/// </summary>
public class ContentReport
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid ReporterUserId { get; set; }

    /// <summary>Which API the content lives in.</summary>
    public ListingArea Area { get; set; }

    public ReportContentType ContentType { get; set; }

    /// <summary>The content's id in its own API.</summary>
    public Guid ContentId { get; set; }

    /// <summary>Who wrote or owns it, when the app knows: the person a take-down or block is about.</summary>
    public Guid? ReportedUserId { get; set; }

    public ReportReason Reason { get; set; }

    public string? Details { get; set; }

    public ReportStatus Status { get; set; } = ReportStatus.Open;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? ResolvedAt { get; set; }

    public Guid? ResolvedByUserId { get; set; }

    public string? ResolutionNote { get; set; }
}

/// <summary>One person blocked another: no messages between them, and the blocker stops seeing their posts.</summary>
public class UserBlock
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid BlockerUserId { get; set; }

    public Guid BlockedUserId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>The shape of a report, used the same way by the code and the database.</summary>
public static class ContentReportFields
{
    public const int DetailsMaxLength = 500;

    public const int ResolutionNoteMaxLength = 500;
}
