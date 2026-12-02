using Asp.Versioning;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Zuno.Api.Authorization;
using Zuno.Application.Modules.AdminConsole;

namespace Zuno.Api.Controllers;

/// <summary>The Super Admin console: counts, money, renewals to keep up, and banner settings.</summary>
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/admin")]
[Authorize(Policy = AuthorizationPolicyNames.RequireSuperAdminRole)]
public class AdminConsoleController(ISender mediator) : ControllerBase
{
    /// <summary>Businesses, customers and workers counted, and what needs the admin today.</summary>
    [HttpGet("overview")]
    public async Task<IActionResult> Overview(CancellationToken cancellationToken) =>
        Ok(await mediator.Send(new AdminOverviewQuery(), cancellationToken));

    /// <param name="period">today, month, year or all (India time). Default month.</param>
    [HttpGet("revenue")]
    public async Task<IActionResult> Revenue([FromQuery] string? period, CancellationToken cancellationToken) =>
        Ok(await mediator.Send(new AdminRevenueQuery(period ?? RevenuePeriods.Month), cancellationToken));

    /// <param name="months">How many months back, this one included (1 to 24). Default 6.</param>
    [HttpGet("revenue/monthly")]
    public async Task<IActionResult> RevenueByMonth([FromQuery] int? months, CancellationToken cancellationToken) =>
        Ok(await mediator.Send(new AdminRevenueByMonthQuery(months ?? 6), cancellationToken));

    [HttpGet("renewals")]
    public async Task<IActionResult> Renewals([FromQuery] bool includeArchived, CancellationToken cancellationToken) =>
        Ok(await mediator.Send(new GetRenewalsQuery(includeArchived), cancellationToken));

    [HttpPost("renewals")]
    public async Task<IActionResult> CreateRenewal([FromBody] CreateRenewalCommand command, CancellationToken cancellationToken) =>
        Ok(await mediator.Send(command, cancellationToken));

    [HttpPut("renewals/{id:guid}")]
    public async Task<IActionResult> UpdateRenewal(Guid id, [FromBody] UpdateRenewalCommand command, CancellationToken cancellationToken)
    {
        command.Id = id;
        return Ok(await mediator.Send(command, cancellationToken));
    }

    [HttpDelete("renewals/{id:guid}")]
    public async Task<IActionResult> DeleteRenewal(Guid id, CancellationToken cancellationToken)
    {
        await mediator.Send(new DeleteRenewalCommand(id), cancellationToken);
        return NoContent();
    }

    /// <summary>Renewed: the date moves on a month or a year; a one-off is archived.</summary>
    [HttpPost("renewals/{id:guid}/renewed")]
    public async Task<IActionResult> MarkRenewed(Guid id, CancellationToken cancellationToken) =>
        Ok(await mediator.Send(new MarkRenewedCommand(id), cancellationToken));

    [HttpGet("banner-settings")]
    public async Task<IActionResult> BannerSettings(CancellationToken cancellationToken) =>
        Ok(await mediator.Send(new GetBannerSettingsQuery(), cancellationToken));

    [HttpPut("banner-settings")]
    public async Task<IActionResult> SaveBannerSettings([FromBody] SaveBannerSettingsCommand command, CancellationToken cancellationToken) =>
        Ok(await mediator.Send(command, cancellationToken));
}

/// <summary>The banner plans on sale and the image rules, for a business choosing a banner.</summary>
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/business/banner-settings")]
[Authorize(Policy = AuthorizationPolicyNames.RequireBusinessOwnerRole)]
public class BusinessBannerSettingsController(ISender mediator) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken cancellationToken) =>
        Ok(await mediator.Send(new GetBannerSettingsQuery(OnSaleOnly: true), cancellationToken));
}
