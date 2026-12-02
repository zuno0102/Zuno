namespace Zuno.Application.Modules.Admin.DTOs;

/// <summary>A business as an admin sees it when deciding whether to let customers find it.</summary>
public class BusinessReviewDto
{
    public Guid Id { get; set; }

    public string BusinessName { get; set; } = string.Empty;

    public string? BusinessType { get; set; }

    public string? GstNumber { get; set; }

    public string? Description { get; set; }

    public string? LogoUrl { get; set; }

    public string? City { get; set; }

    public string? State { get; set; }

    public string OwnerName { get; set; } = string.Empty;

    public string? OwnerEmail { get; set; }

    public string? OwnerPhone { get; set; }

    /// <summary>Pending, Verified or Rejected.</summary>
    public string VerificationStatus { get; set; } = string.Empty;

    public DateTimeOffset? VerifiedAt { get; set; }

    /// <summary>How much they have actually listed — the substance of the decision.</summary>
    public int ActiveServiceCount { get; set; }

    public int CompletedJobCount { get; set; }

    public int OpenDisputeCount { get; set; }

    public DateTimeOffset RegisteredAt { get; set; }

    /// <summary>When the owner last used the app (sign-in or the session refresh each open makes).</summary>
    public DateTimeOffset? LastActiveAt { get; set; }

    /// <summary>Approved and used in the last 30 days.</summary>
    public bool IsActive { get; set; }

    /// <summary>The paid plan running now; null on the free Basic plan.</summary>
    public string? PlanName { get; set; }

    /// <summary>Monthly or Annual; null on Basic.</summary>
    public string? PlanPeriod { get; set; }

    public DateTimeOffset? PlanEndsAt { get; set; }

    /// <summary>The running plan was given free by the Super Admin.</summary>
    public bool PlanGivenFree { get; set; }

    /// <summary>The areas the running plan opens (Service, Rent, Marketplace); empty on Basic.</summary>
    public List<string> PlanAreas { get; set; } = [];
}
