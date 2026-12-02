using Asp.Versioning;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Zuno.Api.Authorization;
using Zuno.Api.Common;
using Zuno.Application.Modules.Moderation;

namespace Zuno.Api.Controllers;

/// <summary>Anybody signed in reports content, in any of the three areas.</summary>
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/reports")]
[Authorize]
public class ReportsController(ISender mediator) : ControllerBase
{
    [HttpGet("reasons")]
    public async Task<IActionResult> Reasons(CancellationToken cancellationToken) =>
        Ok(await mediator.Send(new GetReportReasonsQuery(), cancellationToken));

    [HttpPost]
    public async Task<IActionResult> Submit(SubmitReportCommand command, CancellationToken cancellationToken) =>
        Ok(await mediator.Send(command, cancellationToken));
}

/// <summary>The people the signed-in user blocked.</summary>
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/blocks")]
[Authorize]
public class BlocksController(ISender mediator) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Mine(CancellationToken cancellationToken) =>
        Ok(await mediator.Send(new GetMyBlocksQuery(), cancellationToken));

    [HttpPost("{userId:guid}")]
    public async Task<IActionResult> Block(Guid userId, CancellationToken cancellationToken) =>
        Ok(await mediator.Send(new BlockUserCommand(userId), cancellationToken));

    [HttpDelete("{userId:guid}")]
    public async Task<IActionResult> Unblock(Guid userId, CancellationToken cancellationToken)
    {
        await mediator.Send(new UnblockUserCommand(userId), cancellationToken);
        return NoContent();
    }
}

/// <summary>The Super Admin's list of reports, and settling one.</summary>
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/admin/reports")]
[Authorize(Policy = AuthorizationPolicyNames.RequireSuperAdminRole)]
public class AdminReportsController(ISender mediator) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] string? status, CancellationToken cancellationToken) =>
        Ok(await mediator.Send(new GetAdminReportsQuery(status), cancellationToken));

    [HttpPost("{id:guid}/resolve")]
    public async Task<IActionResult> Resolve(Guid id, [FromBody] ResolveRequest request, CancellationToken cancellationToken) =>
        Ok(await mediator.Send(new ResolveReportCommand { Id = id, Action = request.Action, Note = request.Note }, cancellationToken));

    public record ResolveRequest(string Action, string? Note);
}

/// <summary>
/// For the Rent and Marketplace APIs only, with the key the APIs share: whether two people blocked
/// each other, asked before a message is saved there. Without the key it is 404.
/// </summary>
[ApiController]
[Route("api/v1/internal/blocks")]
[AllowAnonymous]
[InternalApiKey]
[ApiExplorerSettings(IgnoreApi = true)]
public class InternalBlocksController(ISender mediator) : ControllerBase
{
    [HttpGet("check")]
    public async Task<IActionResult> Check([FromQuery] Guid a, [FromQuery] Guid b, CancellationToken cancellationToken) =>
        Ok(await mediator.Send(new IsBlockedEitherWayQuery(a, b), cancellationToken));
}
