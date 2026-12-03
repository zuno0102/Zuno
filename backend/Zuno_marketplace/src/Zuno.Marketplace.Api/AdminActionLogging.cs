using System.Security.Claims;
using Microsoft.AspNetCore.Routing;
using Zuno.Marketplace.Infrastructure.Services;

namespace Zuno.Marketplace.Api;

/// <summary>
/// Reports every change made through this server's admin endpoints (anything but a GET under
/// /admin/) to the admin action log in the Service API, after the response. Never the request's
/// body. Queued, so the admin's request never waits for it.
/// </summary>
public sealed class AdminActionLogging(RequestDelegate next)
{
    /// <summary>Readable labels, by method and the route after "admin/" (constraints removed).</summary>
    public static readonly IReadOnlyDictionary<string, string> Labels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["POST marketplace/categories"] = "Added marketplace category",
        ["PUT marketplace/categories/{id}"] = "Edited marketplace category",
        ["POST marketplace/categories/{categoryId}/sub-categories"] = "Added marketplace sub-category",
        ["PUT marketplace/categories/{categoryId}/sub-categories/{id}"] = "Edited marketplace sub-category",
        ["POST marketplace/categories/{categoryId}/fields"] = "Added marketplace field",
        ["PUT marketplace/categories/{categoryId}/fields/{id}"] = "Edited marketplace field",
        ["PUT marketplace/banners/{id}"] = "Set marketplace banner",
    };

    public async Task InvokeAsync(HttpContext context, AdminActionReporter reporter)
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

        var values = context.GetRouteData().Values;
        var target = (values.TryGetValue("id", out var id) ? id : values.TryGetValue("categoryId", out var cat) ? cat : null)?.ToString();
        Guid? userId = Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var uid) ? uid : null;
        reporter.Report(new AdminActionReport(
            userId, context.User.FindFirstValue(ClaimTypes.Email) ?? context.User.FindFirstValue("email"),
            request.Method, request.Path.Value ?? string.Empty, label, target, status, context.Connection.RemoteIpAddress?.ToString()));
    }

    public static string? AdminRoute(HttpContext context)
    {
        var template = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText;
        var at = template?.IndexOf("admin/", StringComparison.OrdinalIgnoreCase) ?? -1;
        if (template is null || at < 0)
        {
            return null;
        }

        var parts = template[(at + "admin/".Length)..].Split('/')
            .Select(p => p.StartsWith('{') && p.Contains(':') ? p[..p.IndexOf(':')] + "}" : p);
        return string.Join('/', parts);
    }
}
