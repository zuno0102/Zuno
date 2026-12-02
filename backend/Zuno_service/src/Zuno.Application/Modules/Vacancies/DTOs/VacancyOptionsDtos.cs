namespace Zuno.Application.Modules.Vacancies.DTOs;

/// <summary>
/// Everything the vacancy forms need from the server — job types and prices from their tables, and
/// the upload rules from configuration — so none of it is built into the app.
/// </summary>
public class VacancyOptionsDto
{
    public List<VacancyJobTypeDto> JobTypes { get; set; } = [];

    public List<VacancyFeePlanDto> FeePlans { get; set; } = [];

    /// <summary>File types a File field accepts, without the dot.</summary>
    public List<string> AllowedFileExtensions { get; set; } = [];

    public long MaxFileSizeBytes { get; set; }

    /// <summary>Whether the Android app may sell this through Google Play (its billing is set up).</summary>
    public bool GooglePlayBilling { get; set; }

    /// <summary>Whether the iPhone app may sell this through the App Store (its billing is set up).</summary>
    public bool AppStoreBilling { get; set; }
}

public class VacancyJobTypeDto
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public bool HasFixedLength { get; set; }
}

public class VacancyFeePlanDto
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public decimal Amount { get; set; }

    public int ListingDays { get; set; }

    /// <summary>The Google Play product this is sold as in the Android app; null when not sold there.</summary>
    public string? PlayProductId { get; set; }

    /// <summary>The App Store product this is sold as in the iPhone app; null when not sold there.</summary>
    public string? AppStoreProductId { get; set; }

    /// <summary>The in-app price for the website to mention (text only), e.g. <c>₹749</c>.</summary>
    public string? DisplayAppPrice { get; set; }
}
