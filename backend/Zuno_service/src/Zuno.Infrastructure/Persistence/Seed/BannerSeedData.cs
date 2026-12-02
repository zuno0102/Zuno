using Zuno.Domain.Entities;
using Zuno.Domain.Enums;

namespace Zuno.Infrastructure.Persistence.Seed;

/// <summary>
/// The banner plans and image rules Zuno starts with. Starting values only: the Super Admin edits
/// them on the admin page; the ids never change.
/// </summary>
public static class BannerSeedData
{
    private static readonly DateTimeOffset SeedDate = new(2026, 12, 2, 0, 0, 0, TimeSpan.Zero);

    public static readonly Guid RulesId = new("c7777777-0000-0000-0000-000000000001");

    public static BannerPlan[] Plans =>
    [
        Plan(11, ListingArea.Service, 7, 199m),
        Plan(12, ListingArea.Service, 30, 599m),
        Plan(21, ListingArea.Rent, 15, 299m),
        Plan(31, ListingArea.Marketplace, 15, 349m),
    ];

    public static BannerImageRules Rules => new()
    {
        Id = RulesId,
        Width = 1200,
        Height = 400,
        MaxKb = 300,
        AllowedTypes = "jpg,png,webp",
        AllowCrop = true,
        ReviewBeforeShowing = true,
        MaxLivePerArea = 5,
        CreatedDate = SeedDate,
    };

    private static BannerPlan Plan(int order, ListingArea area, int days, decimal price) => new()
    {
        Id = new Guid($"c7777777-0000-0000-0001-{order:D12}"),
        Area = area,
        Days = days,
        Price = price,
        IsActive = true,
        DisplayOrder = (short)order,
        CreatedDate = SeedDate,
    };
}
