using Zuno.Domain.Common;

namespace Zuno.Domain.Entities;

/// <summary>
/// What a business pays to list a vacancy, and for how long. Set by the app owner; each paid vacancy
/// keeps a copy of the amount it was charged, so changing a plan never rewrites past payments.
/// </summary>
public class VacancyFeePlan : BaseEntity
{
    public string Name { get; set; } = string.Empty;

    public decimal Amount { get; set; }

    /// <summary>How many days one payment keeps the vacancy listed.</summary>
    public int ListingDays { get; set; }

    public short SortOrder { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>The Google Play in-app product sold for this, e.g. <c>zuno.plan.all3_monthly</c>; null when not sold there.</summary>
    public string? PlayProductId { get; set; }

    /// <summary>The App Store in-app purchase sold for this; null when not sold there.</summary>
    public string? AppStoreProductId { get; set; }

    /// <summary>
    /// The in-app price as the website may mention it, e.g. <c>₹749</c>. Text only: the apps show the
    /// store's own price, which is set in each store's console.
    /// </summary>
    public string? DisplayAppPrice { get; set; }
}
