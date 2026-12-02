using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Zuno.Application.Common.Interfaces;
using Zuno.Domain.Entities;
using Zuno.Domain.Enums;
using Zuno.Domain.Exceptions;

namespace Zuno.Application.Modules.AdminConsole;

public class RenewalDto
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    public DateOnly RenewsOn { get; set; }

    /// <summary>Days from today in India; negative when overdue.</summary>
    public int DaysLeft { get; set; }

    /// <summary>Monthly, Yearly or Once.</summary>
    public string Repeat { get; set; } = string.Empty;

    public string? Cost { get; set; }

    public string? Url { get; set; }

    public string? Notes { get; set; }

    public bool IsArchived { get; set; }
}

public record GetRenewalsQuery(bool IncludeArchived = false) : IRequest<List<RenewalDto>>;

public abstract class RenewalFields
{
    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    public DateOnly RenewsOn { get; set; }

    /// <summary>Monthly, Yearly or Once.</summary>
    public string Repeat { get; set; } = nameof(RenewalRepeat.Yearly);

    public string? Cost { get; set; }

    public string? Url { get; set; }

    public string? Notes { get; set; }
}

public class CreateRenewalCommand : RenewalFields, IRequest<RenewalDto>;

public class UpdateRenewalCommand : RenewalFields, IRequest<RenewalDto>
{
    public Guid Id { get; set; }
}

public record DeleteRenewalCommand(Guid Id) : IRequest<Unit>;

/// <summary>Renewed: the date moves on by a month or a year, and a one-off is archived.</summary>
public record MarkRenewedCommand(Guid Id) : IRequest<RenewalDto>;

public abstract class RenewalFieldsValidator<T> : AbstractValidator<T>
    where T : RenewalFields
{
    protected RenewalFieldsValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(AdminConsoleFields.NameMaxLength);
        RuleFor(x => x.Description).MaximumLength(AdminConsoleFields.DescriptionMaxLength);
        RuleFor(x => x.RenewsOn).NotEqual(default(DateOnly)).WithMessage("Choose the date it renews on.");
        RuleFor(x => x.Repeat)
            .Must(r => Enum.TryParse<RenewalRepeat>(r, true, out var v) && Enum.IsDefined(v))
            .WithMessage("Repeat must be Monthly, Yearly or Once.");
        RuleFor(x => x.Cost).MaximumLength(AdminConsoleFields.CostMaxLength);
        RuleFor(x => x.Notes).MaximumLength(AdminConsoleFields.NotesMaxLength);
        RuleFor(x => x.Url).MaximumLength(AdminConsoleFields.UrlMaxLength)
            .Must(u => string.IsNullOrWhiteSpace(u) || (Uri.TryCreate(u, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)))
            .WithMessage("Link must be a web address starting with https://.");
    }
}

public class CreateRenewalCommandValidator : RenewalFieldsValidator<CreateRenewalCommand>;

public class UpdateRenewalCommandValidator : RenewalFieldsValidator<UpdateRenewalCommand>
{
    public UpdateRenewalCommandValidator() => RuleFor(x => x.Id).NotEmpty();
}

public class RenewalHandlers(IApplicationDbContext dbContext, IDateTimeProvider clock) :
    IRequestHandler<GetRenewalsQuery, List<RenewalDto>>,
    IRequestHandler<CreateRenewalCommand, RenewalDto>,
    IRequestHandler<UpdateRenewalCommand, RenewalDto>,
    IRequestHandler<DeleteRenewalCommand, Unit>,
    IRequestHandler<MarkRenewedCommand, RenewalDto>
{
    public async Task<List<RenewalDto>> Handle(GetRenewalsQuery request, CancellationToken cancellationToken)
    {
        var today = IndiaTime.Today(clock.UtcNow);
        var rows = await dbContext.RenewalItems
            .AsNoTracking()
            .Where(r => request.IncludeArchived || !r.IsArchived)
            .OrderBy(r => r.IsArchived)
            .ThenBy(r => r.RenewsOn)
            .ToListAsync(cancellationToken);
        return rows.Select(r => ToDto(r, today)).ToList();
    }

    public async Task<RenewalDto> Handle(CreateRenewalCommand request, CancellationToken cancellationToken)
    {
        var item = new RenewalItem();
        Apply(item, request);
        dbContext.RenewalItems.Add(item);
        await dbContext.SaveChangesAsync(cancellationToken);
        return ToDto(item, IndiaTime.Today(clock.UtcNow));
    }

    public async Task<RenewalDto> Handle(UpdateRenewalCommand request, CancellationToken cancellationToken)
    {
        var item = await FindAsync(request.Id, cancellationToken);
        if (item.RenewsOn != request.RenewsOn)
        {
            // A new date starts its reminders afresh.
            item.LastReminderKey = null;
        }

        Apply(item, request);
        await dbContext.SaveChangesAsync(cancellationToken);
        return ToDto(item, IndiaTime.Today(clock.UtcNow));
    }

    public async Task<Unit> Handle(DeleteRenewalCommand request, CancellationToken cancellationToken)
    {
        dbContext.RenewalItems.Remove(await FindAsync(request.Id, cancellationToken));
        await dbContext.SaveChangesAsync(cancellationToken);
        return Unit.Value;
    }

    public async Task<RenewalDto> Handle(MarkRenewedCommand request, CancellationToken cancellationToken)
    {
        var item = await FindAsync(request.Id, cancellationToken);
        item.MarkRenewed();
        await dbContext.SaveChangesAsync(cancellationToken);
        return ToDto(item, IndiaTime.Today(clock.UtcNow));
    }

    private async Task<RenewalItem> FindAsync(Guid id, CancellationToken cancellationToken) =>
        await dbContext.RenewalItems.FirstOrDefaultAsync(r => r.Id == id, cancellationToken)
        ?? throw new EntityNotFoundException(nameof(RenewalItem), id);

    private static void Apply(RenewalItem item, RenewalFields fields)
    {
        item.Name = fields.Name.Trim();
        item.Description = Clean(fields.Description);
        item.RenewsOn = fields.RenewsOn;
        item.Repeat = Enum.Parse<RenewalRepeat>(fields.Repeat, ignoreCase: true);
        item.Cost = Clean(fields.Cost);
        item.Url = Clean(fields.Url);
        item.Notes = Clean(fields.Notes);
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    public static RenewalDto ToDto(RenewalItem r, DateOnly today) => new()
    {
        Id = r.Id,
        Name = r.Name,
        Description = r.Description,
        RenewsOn = r.RenewsOn,
        DaysLeft = r.RenewsOn.DayNumber - today.DayNumber,
        Repeat = r.Repeat.ToString(),
        Cost = r.Cost,
        Url = r.Url,
        Notes = r.Notes,
        IsArchived = r.IsArchived,
    };
}

/// <summary>
/// Reminds every Super Admin before a renewal falls due: 30, 7 and 1 days before, on the day, and every
/// day it is overdue. Each reminder is sent once, and a run after a long sleep sends only the latest
/// one due rather than every one it missed.
/// </summary>
public class RenewalReminders(
    IApplicationDbContext dbContext,
    INotificationSender notifications,
    IEmailService email,
    ILogger<RenewalReminders> logger)
{
    /// <summary>Days before the date when a reminder goes out, furthest first.</summary>
    public static readonly int[] Stages = [30, 7, 1, 0];

    /// <summary>The reminder due for an item today, as a key unique to it; null when none is due.</summary>
    public static string? KeyFor(DateOnly renewsOn, DateOnly today)
    {
        var daysLeft = renewsOn.DayNumber - today.DayNumber;
        if (daysLeft < 0)
        {
            return $"{renewsOn:yyyy-MM-dd}:late{today:MMdd}";
        }

        foreach (var stage in Stages.Reverse())
        {
            if (daysLeft <= stage)
            {
                return $"{renewsOn:yyyy-MM-dd}:{stage}";
            }
        }

        return null;
    }

    public static string Message(RenewalItem item, DateOnly today)
    {
        var daysLeft = item.RenewsOn.DayNumber - today.DayNumber;
        var when = daysLeft switch
        {
            < 0 => $"was due on {item.RenewsOn:d MMM yyyy}, {-daysLeft} {(daysLeft == -1 ? "day" : "days")} ago",
            0 => "is due today",
            1 => "is due tomorrow",
            _ => $"is due in {daysLeft} days, on {item.RenewsOn:d MMM yyyy}",
        };
        return $"{item.Name} {when}." + (item.Cost is null ? string.Empty : $" Cost: {item.Cost}.");
    }

    /// <returns>How many reminders went out.</returns>
    public async Task<int> RunAsync(DateOnly today, CancellationToken cancellationToken)
    {
        var horizon = today.AddDays(Stages[0]);
        var due = await dbContext.RenewalItems
            .Where(r => !r.IsArchived && r.RenewsOn <= horizon)
            .ToListAsync(cancellationToken);

        var toSend = due.Select(r => (Item: r, Key: KeyFor(r.RenewsOn, today)))
            .Where(x => x.Key is not null && x.Key != x.Item.LastReminderKey)
            .ToList();
        if (toSend.Count == 0)
        {
            return 0;
        }

        var admins = await dbContext.Users
            .AsNoTracking()
            .Where(u => u.Role.Name == nameof(UserRoleType.SuperAdmin) && u.IsActive)
            .Select(u => new { u.Id, u.Email })
            .ToListAsync(cancellationToken);

        foreach (var (item, key) in toSend)
        {
            var message = Message(item, today);
            await notifications.NotifyManyAsync(
                admins.Select(a => a.Id), NotificationKind.RenewalDue, "Renewal due", message,
                NotificationTarget.Home, item.Id, cancellationToken);
            foreach (var admin in admins.Where(a => !string.IsNullOrWhiteSpace(a.Email)))
            {
                await email.SendRenewalReminderAsync(admin.Email!, item.Name, message, item.Url, cancellationToken);
            }

            item.LastReminderKey = key;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Sent {Count} renewal reminders to {Admins} Super Admins.", toSend.Count, admins.Count);
        return toSend.Count;
    }
}
