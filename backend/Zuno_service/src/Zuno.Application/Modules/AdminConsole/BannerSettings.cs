using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Zuno.Application.Common.Interfaces;
using Zuno.Domain.Entities;
using Zuno.Domain.Enums;
using Zuno.Domain.Exceptions;

namespace Zuno.Application.Modules.AdminConsole;

public class BannerPlanDto
{
    /// <summary>Null on a new plan in a save; set on every plan read back.</summary>
    public Guid? Id { get; set; }

    /// <summary>Service, Rent or Marketplace: whose home the banner shows on.</summary>
    public string Area { get; set; } = nameof(ListingArea.Service);

    public int Days { get; set; }

    public decimal Price { get; set; }

    public bool IsActive { get; set; } = true;

    public short DisplayOrder { get; set; }

    public string? PlayProductId { get; set; }

    public string? AppStoreProductId { get; set; }
}

public class BannerImageRulesDto
{
    public int Width { get; set; }

    public int Height { get; set; }

    public int MaxKb { get; set; }

    /// <summary>e.g. ["jpg", "png", "webp"].</summary>
    public List<string> AllowedTypes { get; set; } = [];

    public bool AllowCrop { get; set; }

    public bool ReviewBeforeShowing { get; set; }

    public int MaxLivePerArea { get; set; }
}

public class BannerSettingsDto
{
    public List<BannerPlanDto> Plans { get; set; } = [];

    public BannerImageRulesDto Rules { get; set; } = new();
}

/// <summary>Every banner plan, on sale or not, and the image rules: the Super Admin's view.</summary>
public record GetBannerSettingsQuery(bool OnSaleOnly = false) : IRequest<BannerSettingsDto>;

/// <summary>
/// Saves the banner plans and rules. A plan without an id is added; one left out is kept as it was
/// (switch it off to stop selling it, so a banner already bought keeps its terms).
/// </summary>
public class SaveBannerSettingsCommand : IRequest<BannerSettingsDto>
{
    public List<BannerPlanDto> Plans { get; set; } = [];

    public BannerImageRulesDto Rules { get; set; } = new();
}

public class SaveBannerSettingsCommandValidator : AbstractValidator<SaveBannerSettingsCommand>
{
    public SaveBannerSettingsCommandValidator()
    {
        RuleForEach(x => x.Plans).ChildRules(p =>
        {
            p.RuleFor(x => x.Area)
                .Must(a => Enum.TryParse<ListingArea>(a, true, out var v) && Enum.IsDefined(v))
                .WithMessage("Area must be Service, Rent or Marketplace.");
            p.RuleFor(x => x.Days).InclusiveBetween(1, 365).WithMessage("Days must be from 1 to 365.");
            p.RuleFor(x => x.Price).InclusiveBetween(0m, 100000m).WithMessage("Price must be from ₹0 to ₹1,00,000.");
            p.RuleFor(x => x.PlayProductId).MaximumLength(AdminConsoleFields.ProductIdMaxLength);
            p.RuleFor(x => x.AppStoreProductId).MaximumLength(AdminConsoleFields.ProductIdMaxLength);
        });
        RuleFor(x => x.Rules.Width).InclusiveBetween(100, 4000).WithMessage("Width must be from 100 to 4000 pixels.");
        RuleFor(x => x.Rules.Height).InclusiveBetween(100, 4000).WithMessage("Height must be from 100 to 4000 pixels.");
        RuleFor(x => x.Rules.MaxKb).InclusiveBetween(20, 5000).WithMessage("Largest file must be from 20 KB to 5000 KB.");
        RuleFor(x => x.Rules.MaxLivePerArea).InclusiveBetween(1, 20).WithMessage("Banners at once must be from 1 to 20.");
        RuleFor(x => x.Rules.AllowedTypes)
            .Must(t => t.Count > 0 && t.All(type => AdminConsoleFields.BannerFileTypes.Contains(type.Trim().TrimStart('.').ToLowerInvariant())))
            .WithMessage($"File types must be some of: {string.Join(", ", AdminConsoleFields.BannerFileTypes)}.");
    }
}

public class BannerSettingsHandlers(IApplicationDbContext dbContext) :
    IRequestHandler<GetBannerSettingsQuery, BannerSettingsDto>,
    IRequestHandler<SaveBannerSettingsCommand, BannerSettingsDto>
{
    public async Task<BannerSettingsDto> Handle(GetBannerSettingsQuery request, CancellationToken cancellationToken)
    {
        var plans = await dbContext.BannerPlans
            .AsNoTracking()
            .Where(p => !request.OnSaleOnly || p.IsActive)
            .OrderBy(p => p.Area)
            .ThenBy(p => p.DisplayOrder)
            .ThenBy(p => p.Days)
            .ToListAsync(cancellationToken);
        var rules = await RulesAsync(cancellationToken);
        return new BannerSettingsDto { Plans = plans.Select(ToDto).ToList(), Rules = ToDto(rules) };
    }

    public async Task<BannerSettingsDto> Handle(SaveBannerSettingsCommand request, CancellationToken cancellationToken)
    {
        var existing = await dbContext.BannerPlans.ToListAsync(cancellationToken);
        foreach (var dto in request.Plans)
        {
            BannerPlan plan;
            if (dto.Id is { } id)
            {
                plan = existing.FirstOrDefault(p => p.Id == id) ?? throw new EntityNotFoundException(nameof(BannerPlan), id);
            }
            else
            {
                plan = new BannerPlan();
                dbContext.BannerPlans.Add(plan);
            }

            plan.Area = Enum.Parse<ListingArea>(dto.Area, ignoreCase: true);
            plan.Days = dto.Days;
            plan.Price = dto.Price;
            plan.IsActive = dto.IsActive;
            plan.DisplayOrder = dto.DisplayOrder;
            plan.PlayProductId = Clean(dto.PlayProductId);
            plan.AppStoreProductId = Clean(dto.AppStoreProductId);
        }

        var rules = await RulesAsync(cancellationToken);
        rules.Width = request.Rules.Width;
        rules.Height = request.Rules.Height;
        rules.MaxKb = request.Rules.MaxKb;
        rules.AllowedTypes = string.Join(",", request.Rules.AllowedTypes
            .Select(t => t.Trim().TrimStart('.').ToLowerInvariant()).Distinct());
        rules.AllowCrop = request.Rules.AllowCrop;
        rules.ReviewBeforeShowing = request.Rules.ReviewBeforeShowing;
        rules.MaxLivePerArea = request.Rules.MaxLivePerArea;

        await dbContext.SaveChangesAsync(cancellationToken);
        return await Handle(new GetBannerSettingsQuery(), cancellationToken);
    }

    /// <summary>The one rules row; made with the starting values if it was ever lost.</summary>
    private async Task<BannerImageRules> RulesAsync(CancellationToken cancellationToken)
    {
        var rules = await dbContext.BannerImageRules.FirstOrDefaultAsync(cancellationToken);
        if (rules is null)
        {
            rules = new BannerImageRules();
            dbContext.BannerImageRules.Add(rules);
        }

        return rules;
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    public static BannerPlanDto ToDto(BannerPlan p) => new()
    {
        Id = p.Id,
        Area = p.Area.ToString(),
        Days = p.Days,
        Price = p.Price,
        IsActive = p.IsActive,
        DisplayOrder = p.DisplayOrder,
        PlayProductId = p.PlayProductId,
        AppStoreProductId = p.AppStoreProductId,
    };

    public static BannerImageRulesDto ToDto(BannerImageRules r) => new()
    {
        Width = r.Width,
        Height = r.Height,
        MaxKb = r.MaxKb,
        AllowedTypes = r.AllowedTypes.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList(),
        AllowCrop = r.AllowCrop,
        ReviewBeforeShowing = r.ReviewBeforeShowing,
        MaxLivePerArea = r.MaxLivePerArea,
    };
}
