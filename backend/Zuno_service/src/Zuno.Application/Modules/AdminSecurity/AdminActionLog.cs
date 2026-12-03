using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Zuno.Application.Common.Interfaces;
using Zuno.Domain.Entities;

namespace Zuno.Application.Modules.AdminSecurity;

/// <summary>What one admin action is, before it is saved.</summary>
public record AdminActionEntry(
    Guid? AdminUserId,
    string? AdminName,
    string Area,
    string Method,
    string Path,
    string Action,
    string? Target,
    int StatusCode,
    string? Ip);

/// <summary>
/// Writes the admin action log. Never throws: a log that can't be written is a warning, not a
/// reason to fail the admin's request, which has already happened.
/// </summary>
public class AdminActionLog(
    IApplicationDbContext dbContext,
    IDateTimeProvider clock,
    ILogger<AdminActionLog> logger)
{
    public async Task RecordAsync(AdminActionEntry entry, CancellationToken cancellationToken)
    {
        try
        {
            var name = entry.AdminName;
            if (string.IsNullOrWhiteSpace(name) && entry.AdminUserId is { } id)
            {
                name = await dbContext.Users.IgnoreQueryFilters().AsNoTracking()
                    .Where(u => u.Id == id)
                    .Select(u => (u.FirstName + " " + u.LastName).Trim() + (u.Email != null ? " · " + u.Email : string.Empty))
                    .FirstOrDefaultAsync(cancellationToken);
            }

            dbContext.AdminActions.Add(new AdminAction
            {
                At = clock.UtcNow,
                AdminUserId = entry.AdminUserId,
                AdminName = Clip(string.IsNullOrWhiteSpace(name) ? "Unknown" : name, AdminActionFields.NameMaxLength),
                Area = AdminActionAreas.All.Contains(entry.Area) ? entry.Area : AdminActionAreas.Service,
                Method = Clip(entry.Method.ToUpperInvariant(), AdminActionFields.MethodMaxLength),
                Path = Clip(entry.Path, AdminActionFields.PathMaxLength),
                Action = Clip(entry.Action, AdminActionFields.ActionMaxLength),
                Target = entry.Target is null ? null : Clip(entry.Target, AdminActionFields.TargetMaxLength),
                StatusCode = entry.StatusCode,
                Ip = entry.Ip is null ? null : Clip(entry.Ip, AdminActionFields.IpMaxLength),
            });
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "An admin action ({Action}) could not be written to the log.", entry.Action);
        }
    }

    private static string Clip(string value, int max) => value.Length <= max ? value : value[..max];
}

public class AdminActionDto
{
    public Guid Id { get; set; }

    public DateTimeOffset At { get; set; }

    public Guid? AdminUserId { get; set; }

    public string AdminName { get; set; } = string.Empty;

    public string Area { get; set; } = string.Empty;

    public string Method { get; set; } = string.Empty;

    public string Path { get; set; } = string.Empty;

    public string Action { get; set; } = string.Empty;

    public string? Target { get; set; }

    public int StatusCode { get; set; }

    /// <summary>"Done", "Refused" or "Failed", from the status code.</summary>
    public string Result { get; set; } = string.Empty;

    public string? Ip { get; set; }
}

/// <summary>The log, newest first; <see cref="Before"/> pages further back.</summary>
public record GetAdminActionsQuery(string? Search = null, string? Area = null, int Take = 100, DateTimeOffset? Before = null)
    : IRequest<List<AdminActionDto>>;

public class GetAdminActionsQueryValidator : AbstractValidator<GetAdminActionsQuery>
{
    public GetAdminActionsQueryValidator()
    {
        RuleFor(x => x.Take).InclusiveBetween(1, 200);
        RuleFor(x => x.Area).Must(a => a is null || a.Length == 0 || AdminActionAreas.All.Contains(a))
            .WithMessage("Area must be Service, Rent or Marketplace.");
    }
}

public class GetAdminActionsQueryHandler(IApplicationDbContext dbContext)
    : IRequestHandler<GetAdminActionsQuery, List<AdminActionDto>>
{
    public async Task<List<AdminActionDto>> Handle(GetAdminActionsQuery request, CancellationToken cancellationToken)
    {
        var query = dbContext.AdminActions.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(request.Area))
        {
            query = query.Where(a => a.Area == request.Area);
        }

        if (request.Before is { } before)
        {
            query = query.Where(a => a.At < before);
        }

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim().ToLower();
            query = query.Where(a => a.Action.ToLower().Contains(term) || a.AdminName.ToLower().Contains(term)
                || (a.Target != null && a.Target.ToLower().Contains(term)) || a.Path.ToLower().Contains(term));
        }

        var rows = await query.OrderByDescending(a => a.At).Take(request.Take).ToListAsync(cancellationToken);
        return rows.Select(a => new AdminActionDto
        {
            Id = a.Id,
            At = a.At,
            AdminUserId = a.AdminUserId,
            AdminName = a.AdminName,
            Area = a.Area,
            Method = a.Method,
            Path = a.Path,
            Action = a.Action,
            Target = a.Target,
            StatusCode = a.StatusCode,
            Result = ResultOf(a.StatusCode),
            Ip = a.Ip,
        }).ToList();
    }

    public static string ResultOf(int statusCode) => statusCode switch
    {
        >= 200 and < 300 => "Done",
        401 or 403 => "Refused",
        _ => "Failed",
    };
}

/// <summary>An admin action the Rent or Marketplace server did, reported over the internal channel.</summary>
public class RecordAreaAdminActionCommand : IRequest<Unit>
{
    public Guid? AdminUserId { get; set; }

    public string? AdminEmail { get; set; }

    public string Area { get; set; } = string.Empty;

    public string Method { get; set; } = string.Empty;

    public string Path { get; set; } = string.Empty;

    public string Action { get; set; } = string.Empty;

    public string? Target { get; set; }

    public int StatusCode { get; set; }

    public string? Ip { get; set; }
}

public class RecordAreaAdminActionCommandValidator : AbstractValidator<RecordAreaAdminActionCommand>
{
    public RecordAreaAdminActionCommandValidator()
    {
        RuleFor(x => x.Area).Must(a => a == AdminActionAreas.Rent || a == AdminActionAreas.Marketplace)
            .WithMessage("Only the Rent and Marketplace servers report here.");
        RuleFor(x => x.Method).NotEmpty().MaximumLength(AdminActionFields.MethodMaxLength);
        RuleFor(x => x.Path).NotEmpty().MaximumLength(AdminActionFields.PathMaxLength);
        RuleFor(x => x.Action).NotEmpty().MaximumLength(AdminActionFields.ActionMaxLength);
    }
}

public class RecordAreaAdminActionCommandHandler(AdminActionLog log) : IRequestHandler<RecordAreaAdminActionCommand, Unit>
{
    public async Task<Unit> Handle(RecordAreaAdminActionCommand request, CancellationToken cancellationToken)
    {
        // The name is looked up here from the account, so an area server can't put a false one in.
        await log.RecordAsync(new AdminActionEntry(
            request.AdminUserId,
            request.AdminUserId is null ? request.AdminEmail : null,
            request.Area, request.Method, request.Path, request.Action, request.Target, request.StatusCode, request.Ip),
            cancellationToken);
        return Unit.Value;
    }
}
