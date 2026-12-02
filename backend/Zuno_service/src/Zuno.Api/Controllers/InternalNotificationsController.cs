using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Zuno.Api.Common;
using Zuno.Application.Modules.Notifications.Commands.NotifyFromArea;

namespace Zuno.Api.Controllers;

/// <summary>
/// For the Rent and Marketplace APIs only, with the key the APIs share: tells somebody about a rent
/// or Marketplace order through the one bell. No sign-in; without the key it is 404.
/// </summary>
[ApiController]
[Route("api/v1/internal/notifications")]
[AllowAnonymous]
[InternalApiKey]
[ApiExplorerSettings(IgnoreApi = true)]
public class InternalNotificationsController(ISender mediator) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Notify([FromBody] NotifyFromAreaCommand command, CancellationToken cancellationToken)
    {
        await mediator.Send(command, cancellationToken);
        return NoContent();
    }
}
