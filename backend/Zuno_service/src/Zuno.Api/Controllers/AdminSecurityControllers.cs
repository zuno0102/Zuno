using Asp.Versioning;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Zuno.Api.Authorization;
using Zuno.Api.Common;
using Zuno.Api.RateLimiting;
using Zuno.Application.Modules.AdminSecurity;

namespace Zuno.Api.Controllers;

/// <summary>
/// The Super Admin's second sign-in step and their account's two-step settings. Rate limited like
/// the password sign-in (5 a minute per address).
/// </summary>
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/auth")]
public class AdminTwoFactorController(ISender mediator) : ControllerBase
{
    /// <summary>The code from the authenticator app (or a backup code) after the password.</summary>
    [AllowAnonymous]
    [HttpPost("login/two-factor")]
    [EnableRateLimiting(RateLimiterExtensions.AuthPolicy)]
    public async Task<IActionResult> TwoFactor(TwoFactorLoginCommand command, CancellationToken cancellationToken)
    {
        command.IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
        return Ok(await mediator.Send(command, cancellationToken));
    }

    /// <summary>First sign-in: proves the authenticator app was linked, then signs in with backup codes.</summary>
    [AllowAnonymous]
    [HttpPost("login/two-factor/setup")]
    [EnableRateLimiting(RateLimiterExtensions.AuthPolicy)]
    public async Task<IActionResult> Setup(TwoFactorSetupCommand command, CancellationToken cancellationToken)
    {
        command.IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
        return Ok(await mediator.Send(command, cancellationToken));
    }

    [HttpGet("me/two-factor")]
    [Authorize(Policy = AuthorizationPolicyNames.RequireSuperAdminRole)]
    public async Task<IActionResult> Status(CancellationToken cancellationToken) =>
        Ok(await mediator.Send(new GetTwoFactorStatusQuery(), cancellationToken));

    /// <summary>Replaces the backup codes; needs a current code from the app.</summary>
    [HttpPost("me/two-factor/recovery-codes")]
    [Authorize(Policy = AuthorizationPolicyNames.RequireSuperAdminRole)]
    [EnableRateLimiting(RateLimiterExtensions.AuthPolicy)]
    public async Task<IActionResult> NewRecoveryCodes(NewRecoveryCodesCommand command, CancellationToken cancellationToken) =>
        Ok(await mediator.Send(command, cancellationToken));
}

/// <summary>What Super Admins did on the admin website, newest first.</summary>
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/admin/actions")]
[Authorize(Policy = AuthorizationPolicyNames.RequireSuperAdminRole)]
public class AdminActionsController(ISender mediator) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(
        [FromQuery] string? search,
        [FromQuery] string? area,
        [FromQuery] int? take,
        [FromQuery] DateTimeOffset? before,
        CancellationToken cancellationToken) =>
        Ok(await mediator.Send(new GetAdminActionsQuery(search, area, take ?? 100, before), cancellationToken));
}

/// <summary>Where the Rent and Marketplace servers report their admin actions, behind the shared key.</summary>
[ApiController]
[Route("api/v1/internal/admin-actions")]
[AllowAnonymous]
[InternalApiKey]
[ApiExplorerSettings(IgnoreApi = true)]
public class InternalAdminActionsController(ISender mediator) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Record([FromBody] RecordAreaAdminActionCommand command, CancellationToken cancellationToken)
    {
        await mediator.Send(command, cancellationToken);
        return NoContent();
    }
}
