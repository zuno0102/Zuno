using System.Security.Claims;
using Microsoft.AspNetCore.Routing;
using Zuno.Application.Modules.AdminSecurity;
using Zuno.Domain.Entities;

namespace Zuno.Api.Common;

/// <summary>
/// Writes every change made through the admin endpoints (/admin/…, anything but a GET) to the
/// admin action log, after the response: who, what, to which item, and whether it was done or
/// refused. Never the request's body, so no typed value or secret reaches the log.
/// </summary>
public sealed class AdminActionLogging(RequestDelegate next)
{
    /// <summary>
    /// Readable labels, keyed by method and the route after "admin/" (constraints removed). One
    /// place: a new admin endpoint without a label is logged as "METHOD path".
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> Labels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["POST businesses/{id}/approve"] = "Approved business",
        ["POST businesses/{id}/reject"] = "Rejected business",
        ["POST pricing/give"] = "Gave plan",
        ["PUT pricing/plans/{id}"] = "Saved plan price",
        ["POST pricing/hiring-plans"] = "Added hiring post plan",
        ["PUT pricing/hiring-plans/{id}"] = "Saved hiring post plan",
        ["POST reports/{id}/resolve"] = "Resolved report",
        ["POST renewals"] = "Added renewal",
        ["PUT renewals/{id}"] = "Edited renewal",
        ["DELETE renewals/{id}"] = "Deleted renewal",
        ["POST renewals/{id}/renewed"] = "Renewed",
        ["PUT banner-settings"] = "Saved banner plans and rules",
        ["POST catalog/categories"] = "Added category",
        ["PUT catalog/categories/{id}"] = "Edited category",
        ["PUT catalog/categories/{id}/icon"] = "Changed category icon",
        ["POST catalog/categories/{categoryId}/sub-categories"] = "Added sub-category",
        ["PUT catalog/sub-categories/{id}"] = "Edited sub-category",
        ["PUT banners/services/{id}"] = "Set service banner",
    };

    public async Task InvokeAsync(HttpContext context, AdminActionLog log)
    {
        await next(context);

        var request = context.Request;
        if (HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method) || HttpMethods.IsOptions(request.Method))
        {
            return;
        }

        var route = AdminRoute(context);
        var status = context.Response.StatusCode;
        if (route is null || !(status is >= 200 and < 300 || status == StatusCodes.Status403Forbidden))
        {
            return;
        }

        var key = $"{request.Method.ToUpperInvariant()} {route}";
        var label = Labels.TryGetValue(key, out var known) ? known : key;
        if (status == StatusCodes.Status403Forbidden)
        {
            label = $"Refused: {label}";
        }

        Guid? userId = Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
        await log.RecordAsync(new AdminActionEntry(
            userId, null, AdminActionAreas.Service, request.Method, request.Path.Value ?? string.Empty, label,
            Target(context), status, context.Connection.RemoteIpAddress?.ToString()), context.RequestAborted);
    }

    /// <summary>"businesses/{id}/approve" for an admin endpoint; null for anything else.</summary>
    public static string? AdminRoute(HttpContext context)
    {
        var template = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText;
        if (template is null)
        {
            return null;
        }

        var at = template.IndexOf("admin/", StringComparison.OrdinalIgnoreCase);
        if (at < 0)
        {
            return null;
        }

        // "{id:guid}" → "{id}", so the labels don't depend on how a route constrains its values.
        var parts = template[(at + "admin/".Length)..].Split('/')
            .Select(p => p.StartsWith('{') && p.Contains(':') ? p[..p.IndexOf(':')] + "}" : p);
        return string.Join('/', parts);
    }

    /// <summary>The item the action was on: the route's id, else its category id.</summary>
    public static string? Target(HttpContext context)
    {
        var values = context.GetRouteData().Values;
        return (values.TryGetValue("id", out var id) ? id : values.TryGetValue("categoryId", out var cat) ? cat : null)?.ToString();
    }
}
