using Zuno.Domain.Common;
using Zuno.Domain.Enums;

namespace Zuno.Domain.Entities;

/// <summary>
/// Something Zuno pays to keep running (the domain, a server, a store account), with the date it must
/// be renewed by. The Super Admin enters each one; reminders go out before the date.
/// </summary>
public class RenewalItem : BaseEntity
{
    public string Name { get; set; } = string.Empty;

    /// <summary>What it is for, e.g. "Service, Rent and Marketplace APIs".</summary>
    public string? Description { get; set; }

    public DateOnly RenewsOn { get; set; }

    public RenewalRepeat Repeat { get; set; } = RenewalRepeat.Yearly;

    /// <summary>Free text, e.g. "₹899" or "$21 a month" or "Pay as you go".</summary>
    public string? Cost { get; set; }

    /// <summary>Where it is renewed, e.g. the provider's billing page.</summary>
    public string? Url { get; set; }

    public string? Notes { get; set; }

    /// <summary>A one-off that was renewed: kept for the record, no longer reminded.</summary>
    public bool IsArchived { get; set; }

    /// <summary>
    /// The last reminder sent, as "renew date:stage" (stage 30, 7, 1, 0, or an overdue day), so the
    /// daily run sends each reminder once even if it runs several times a day.
    /// </summary>
    public string? LastReminderKey { get; set; }

    /// <summary>Moves the date on after a renewal; a one-off is archived instead.</summary>
    public void MarkRenewed()
    {
        LastReminderKey = null;
        switch (Repeat)
        {
            case RenewalRepeat.Monthly:
                RenewsOn = RenewsOn.AddMonths(1);
                break;
            case RenewalRepeat.Yearly:
                RenewsOn = RenewsOn.AddYears(1);
                break;
            default:
                IsArchived = true;
                break;
        }
    }
}

/// <summary>A banner a business can buy: where it shows and for how long. Prices are the Super Admin's.</summary>
public class BannerPlan : BaseEntity
{
    public ListingArea Area { get; set; }

    public int Days { get; set; }

    /// <summary>The website price (Razorpay). The apps show the store's own price.</summary>
    public decimal Price { get; set; }

    public bool IsActive { get; set; } = true;

    public short DisplayOrder { get; set; }

    public string? PlayProductId { get; set; }

    public string? AppStoreProductId { get; set; }
}

/// <summary>The rules a business's banner image must meet. Exactly one row.</summary>
public class BannerImageRules : BaseEntity
{
    public int Width { get; set; } = 1200;

    public int Height { get; set; } = 400;

    public int MaxKb { get; set; } = 300;

    /// <summary>Comma-separated file types, e.g. "jpg,png,webp".</summary>
    public string AllowedTypes { get; set; } = "jpg,png,webp";

    /// <summary>A slightly different size is accepted and cropped to the shape in the app.</summary>
    public bool AllowCrop { get; set; } = true;

    /// <summary>Each banner waits for the Super Admin before it shows.</summary>
    public bool ReviewBeforeShowing { get; set; } = true;

    public int MaxLivePerArea { get; set; } = 5;
}

/// <summary>The shape of these rows, used the same way by the code and the database.</summary>
public static class AdminConsoleFields
{
    public const int NameMaxLength = 100;

    public const int DescriptionMaxLength = 200;

    public const int CostMaxLength = 50;

    public const int UrlMaxLength = 300;

    public const int NotesMaxLength = 500;

    public const int ReminderKeyMaxLength = 40;

    public const int ProductIdMaxLength = 100;

    public const int AllowedTypesMaxLength = 50;

    /// <summary>The file types a banner may be.</summary>
    public static readonly string[] BannerFileTypes = ["jpg", "jpeg", "png", "webp"];
}
