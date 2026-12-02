using System.Text.RegularExpressions;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Zuno.Rent.Application.Categories;
using Zuno.Rent.Application.Common;
using Zuno.Rent.Domain.Entities;
using Zuno.Rent.Domain.Exceptions;

namespace Zuno.Rent.Application.Admin;

/// <summary>A rent category as the Super Admin sees it: on or off, with every sub-category.</summary>
public class AdminRentalCategoryDto
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Slug { get; set; } = string.Empty;

    public string? IconName { get; set; }

    public short DisplayOrder { get; set; }

    public bool IsActive { get; set; }

    public decimal MaxCancelPercent { get; set; }

    public List<AdminRentalSubCategoryDto> SubCategories { get; set; } = [];
}

public class AdminRentalSubCategoryDto
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Slug { get; set; } = string.Empty;

    public short DisplayOrder { get; set; }

    public bool IsActive { get; set; }

    /// <summary>Its own cancellation limit; null uses the category's.</summary>
    public decimal? MaxCancelPercent { get; set; }
}

public class GetAdminRentalCategoriesQuery : IRequest<List<AdminRentalCategoryDto>>;

public abstract class RentalCategoryFields
{
    public string Name { get; set; } = string.Empty;

    public string? IconName { get; set; }

    public short DisplayOrder { get; set; }

    /// <summary>Switching it off is how a category is removed: items already in it keep it.</summary>
    public bool IsActive { get; set; } = true;

    public decimal MaxCancelPercent { get; set; }
}

public class CreateRentalCategoryCommand : RentalCategoryFields, IRequest<AdminRentalCategoryDto>;

public class UpdateRentalCategoryCommand : RentalCategoryFields, IRequest<AdminRentalCategoryDto>
{
    public Guid Id { get; set; }
}

public abstract class RentalSubCategoryFields
{
    public Guid CategoryId { get; set; }

    public string Name { get; set; } = string.Empty;

    public short DisplayOrder { get; set; }

    public bool IsActive { get; set; } = true;

    public decimal? MaxCancelPercent { get; set; }
}

public class CreateRentalSubCategoryCommand : RentalSubCategoryFields, IRequest<AdminRentalCategoryDto>;

public class UpdateRentalSubCategoryCommand : RentalSubCategoryFields, IRequest<AdminRentalCategoryDto>
{
    public Guid Id { get; set; }
}

public static class RentalCategoryLimits
{
    public const int NameMaxLength = 100;

    public const int IconNameMaxLength = 50;
}

public abstract class RentalCategoryFieldsValidator<T> : AbstractValidator<T>
    where T : RentalCategoryFields
{
    protected RentalCategoryFieldsValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(RentalCategoryLimits.NameMaxLength)
            .Matches("[A-Za-z0-9]").WithMessage("Name must have a letter or digit.");
        RuleFor(x => x.IconName).MaximumLength(RentalCategoryLimits.IconNameMaxLength);
        RuleFor(x => x.DisplayOrder).GreaterThanOrEqualTo((short)0);
        RuleFor(x => x.MaxCancelPercent).InclusiveBetween(0m, 100m).WithMessage("Cancellation limit must be from 0 to 100 percent.");
    }
}

public class CreateRentalCategoryCommandValidator : RentalCategoryFieldsValidator<CreateRentalCategoryCommand>;

public class UpdateRentalCategoryCommandValidator : RentalCategoryFieldsValidator<UpdateRentalCategoryCommand>
{
    public UpdateRentalCategoryCommandValidator() => RuleFor(x => x.Id).NotEmpty();
}

public abstract class RentalSubCategoryFieldsValidator<T> : AbstractValidator<T>
    where T : RentalSubCategoryFields
{
    protected RentalSubCategoryFieldsValidator()
    {
        RuleFor(x => x.CategoryId).NotEmpty();
        RuleFor(x => x.Name).NotEmpty().MaximumLength(RentalCategoryLimits.NameMaxLength)
            .Matches("[A-Za-z0-9]").WithMessage("Name must have a letter or digit.");
        RuleFor(x => x.DisplayOrder).GreaterThanOrEqualTo((short)0);
        RuleFor(x => x.MaxCancelPercent).InclusiveBetween(0m, 100m).When(x => x.MaxCancelPercent is not null)
            .WithMessage("Cancellation limit must be from 0 to 100 percent.");
    }
}

public class CreateRentalSubCategoryCommandValidator : RentalSubCategoryFieldsValidator<CreateRentalSubCategoryCommand>;

public class UpdateRentalSubCategoryCommandValidator : RentalSubCategoryFieldsValidator<UpdateRentalSubCategoryCommand>
{
    public UpdateRentalSubCategoryCommandValidator() => RuleFor(x => x.Id).NotEmpty();
}

/// <summary>The Super Admin's rent category and sub-category edits. Every save clears the cached list businesses read.</summary>
public partial class RentalCategoryAdminHandlers(IRentDbContext dbContext, IMemoryCache cache) :
    IRequestHandler<GetAdminRentalCategoriesQuery, List<AdminRentalCategoryDto>>,
    IRequestHandler<CreateRentalCategoryCommand, AdminRentalCategoryDto>,
    IRequestHandler<UpdateRentalCategoryCommand, AdminRentalCategoryDto>,
    IRequestHandler<CreateRentalSubCategoryCommand, AdminRentalCategoryDto>,
    IRequestHandler<UpdateRentalSubCategoryCommand, AdminRentalCategoryDto>
{
    public async Task<List<AdminRentalCategoryDto>> Handle(GetAdminRentalCategoriesQuery request, CancellationToken cancellationToken)
    {
        var categories = await dbContext.RentalCategories
            .AsNoTracking()
            .Include(c => c.SubCategories)
            .OrderBy(c => c.DisplayOrder)
            .ThenBy(c => c.Name)
            .ToListAsync(cancellationToken);
        return categories.Select(ToDto).ToList();
    }

    public async Task<AdminRentalCategoryDto> Handle(CreateRentalCategoryCommand request, CancellationToken cancellationToken)
    {
        var slug = Slug(request.Name);
        if (await dbContext.RentalCategories.AnyAsync(c => c.Slug == slug, cancellationToken))
        {
            throw new DomainException("A category with this name already exists.");
        }

        var category = new RentalCategory { Slug = slug };
        Apply(category, request);
        dbContext.RentalCategories.Add(category);
        return await SaveAsync(category.Id, cancellationToken);
    }

    public async Task<AdminRentalCategoryDto> Handle(UpdateRentalCategoryCommand request, CancellationToken cancellationToken)
    {
        var category = await dbContext.RentalCategories.FirstOrDefaultAsync(c => c.Id == request.Id, cancellationToken)
            ?? throw new EntityNotFoundException(nameof(RentalCategory), request.Id);

        // The slug stays as made: items and links already use it.
        Apply(category, request);
        return await SaveAsync(category.Id, cancellationToken);
    }

    public async Task<AdminRentalCategoryDto> Handle(CreateRentalSubCategoryCommand request, CancellationToken cancellationToken)
    {
        await EnsureCategoryAsync(request.CategoryId, cancellationToken);
        var slug = Slug(request.Name);
        if (await dbContext.RentalSubCategories.AnyAsync(s => s.RentalCategoryId == request.CategoryId && s.Slug == slug, cancellationToken))
        {
            throw new DomainException("This category already has a sub-category with this name.");
        }

        var sub = new RentalSubCategory { RentalCategoryId = request.CategoryId, Slug = slug };
        Apply(sub, request);
        dbContext.RentalSubCategories.Add(sub);
        return await SaveAsync(request.CategoryId, cancellationToken);
    }

    public async Task<AdminRentalCategoryDto> Handle(UpdateRentalSubCategoryCommand request, CancellationToken cancellationToken)
    {
        var sub = await dbContext.RentalSubCategories
            .FirstOrDefaultAsync(s => s.Id == request.Id && s.RentalCategoryId == request.CategoryId, cancellationToken)
            ?? throw new EntityNotFoundException(nameof(RentalSubCategory), request.Id);
        Apply(sub, request);
        return await SaveAsync(request.CategoryId, cancellationToken);
    }

    private async Task EnsureCategoryAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!await dbContext.RentalCategories.AnyAsync(c => c.Id == id, cancellationToken))
        {
            throw new EntityNotFoundException(nameof(RentalCategory), id);
        }
    }

    private async Task<AdminRentalCategoryDto> SaveAsync(Guid categoryId, CancellationToken cancellationToken)
    {
        await dbContext.SaveChangesAsync(cancellationToken);
        cache.Remove(GetRentalCategoriesQueryHandler.CacheKey);
        var category = await dbContext.RentalCategories
            .AsNoTracking()
            .Include(c => c.SubCategories)
            .FirstAsync(c => c.Id == categoryId, cancellationToken);
        return ToDto(category);
    }

    private static void Apply(RentalCategory category, RentalCategoryFields fields)
    {
        category.Name = fields.Name.Trim();
        category.IconName = string.IsNullOrWhiteSpace(fields.IconName) ? null : fields.IconName.Trim();
        category.DisplayOrder = fields.DisplayOrder;
        category.IsActive = fields.IsActive;
        category.MaxCancelPercent = fields.MaxCancelPercent;
    }

    private static void Apply(RentalSubCategory sub, RentalSubCategoryFields fields)
    {
        sub.Name = fields.Name.Trim();
        sub.DisplayOrder = fields.DisplayOrder;
        sub.IsActive = fields.IsActive;
        sub.MaxCancelPercent = fields.MaxCancelPercent;
    }

    public static string Slug(string name) => NonSlug().Replace(name.Trim().ToLowerInvariant(), "-").Trim('-');

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonSlug();

    private static AdminRentalCategoryDto ToDto(RentalCategory c) => new()
    {
        Id = c.Id,
        Name = c.Name,
        Slug = c.Slug,
        IconName = c.IconName,
        DisplayOrder = c.DisplayOrder,
        IsActive = c.IsActive,
        MaxCancelPercent = c.MaxCancelPercent,
        SubCategories = c.SubCategories
            .Where(s => !s.IsDeleted)
            .OrderBy(s => s.DisplayOrder)
            .ThenBy(s => s.Name)
            .Select(s => new AdminRentalSubCategoryDto
            {
                Id = s.Id,
                Name = s.Name,
                Slug = s.Slug,
                DisplayOrder = s.DisplayOrder,
                IsActive = s.IsActive,
                MaxCancelPercent = s.MaxCancelPercent,
            })
            .ToList(),
    };
}
