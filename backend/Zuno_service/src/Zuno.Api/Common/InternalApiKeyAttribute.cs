using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Options;
using Zuno.Application.Common.Settings;

namespace Zuno.Api.Common;

/// <summary>
/// Lets a request in only with the key the three Zuno APIs share; anything else is 404, so the
/// endpoint does not exist to the outside. With no key configured every call is refused. The same
/// guard the Rent and Marketplace APIs put on their internal endpoints.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class InternalApiKeyAttribute : Attribute, IAuthorizationFilter
{
    public void OnAuthorization(AuthorizationFilterContext context)
    {
        var key = context.HttpContext.RequestServices.GetRequiredService<IOptions<InternalApiSettings>>().Value.Key;
        var sent = context.HttpContext.Request.Headers[InternalApiSettings.HeaderName].ToString();
        if (string.IsNullOrWhiteSpace(key)
            || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(sent), Encoding.UTF8.GetBytes(key)))
        {
            context.Result = new NotFoundResult();
        }
    }
}
