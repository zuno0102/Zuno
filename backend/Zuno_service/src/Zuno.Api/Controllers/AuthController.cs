using Asp.Versioning;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Zuno.Api.Uploads;
using Zuno.Api.Common;
using Zuno.Api.RateLimiting;
using Zuno.Application.Common.Interfaces;
using Zuno.Application.Common.Settings;
using Zuno.Application.Modules.Authentication.Commands.SetMyAccountPhoto;
using Zuno.Application.Modules.Authentication.Commands.ChangePassword;
using Zuno.Application.Modules.Authentication.Commands.DeleteMyAccount;
using Zuno.Application.Modules.Authentication.Commands.ForgotPassword;
using Zuno.Application.Modules.Authentication.Commands.Login;
using Zuno.Application.Modules.Authentication.Commands.RefreshToken;
using Zuno.Application.Modules.Authentication.Commands.Register;
using Zuno.Application.Modules.Authentication.Commands.RevokeToken;
using Zuno.Application.Modules.Authentication.Commands.UpdateMyAccount;
using Zuno.Application.Modules.Authentication.Commands.ResetPassword;
using Zuno.Application.Modules.Authentication.PhoneCheck;
using Zuno.Application.Modules.Authentication.Queries.GetCurrentUser;

namespace Zuno.Api.Controllers;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/auth")]
public class AuthController(
    ISender mediator,
    ICurrentUserService currentUserService,
    IFileStorageService fileStorageService,
    IOptions<FileStorageSettings> fileStorageSettings) : ControllerBase
{
    /// <summary>What a profile picture may be. Matches the worker photo endpoint.</summary>

    // Marked one by one rather than on the controller: the application denies anything that does not
    // say otherwise, and a class-level AllowAnonymous would silently override the [Authorize] on
    // change-password, revoke-token and me — which the compiler refuses outright.
    [AllowAnonymous]
    [HttpPost("register")]
    [EnableRateLimiting(RateLimiterExtensions.AuthPolicy)]
    public async Task<IActionResult> Register(RegisterUserCommand command, CancellationToken cancellationToken)
    {
        command.IpAddress = GetIpAddress();
        var result = await mediator.Send(command, cancellationToken);
        return Ok(result);
    }

    /// <summary>
    /// Checks the sign-up form and sends the SMS code to its mobile. <c>required</c> false means the
    /// mobile check is off and the account can be created straight away.
    /// </summary>
    [AllowAnonymous]
    [HttpPost("register/send-code")]
    [EnableRateLimiting(RateLimiterExtensions.AuthPolicy)]
    public async Task<IActionResult> SendSignUpCode(SendSignUpCodeCommand command, CancellationToken cancellationToken)
        => Ok(await mediator.Send(command, cancellationToken));

    [AllowAnonymous]
    [HttpPost("login")]
    [EnableRateLimiting(RateLimiterExtensions.AuthPolicy)]
    public async Task<IActionResult> Login(LoginCommand command, CancellationToken cancellationToken)
    {
        command.IpAddress = GetIpAddress();
        var result = await mediator.Send(command, cancellationToken);
        return Ok(result);
    }

    // Carries a credential, so it is throttled like the others: without this, a stolen or guessed
    // refresh token could be tried against the endpoint as fast as the network allows.
    [AllowAnonymous]
    [HttpPost("refresh-token")]
    [EnableRateLimiting(RateLimiterExtensions.AuthPolicy)]
    public async Task<IActionResult> RefreshToken(RefreshTokenCommand command, CancellationToken cancellationToken)
    {
        command.IpAddress = GetIpAddress();
        var result = await mediator.Send(command, cancellationToken);
        return Ok(result);
    }

    [HttpPost("revoke-token")]
    [Authorize]
    public async Task<IActionResult> RevokeToken(RevokeTokenCommand command, CancellationToken cancellationToken)
    {
        command.IpAddress = GetIpAddress();
        await mediator.Send(command, cancellationToken);
        return NoContent();
    }

    [AllowAnonymous]
    [HttpPost("forgot-password")]
    [EnableRateLimiting(RateLimiterExtensions.AuthPolicy)]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordCommand command, CancellationToken cancellationToken)
    {
        await mediator.Send(command, cancellationToken);
        return NoContent();
    }

    // The reset token is the only thing standing between a stranger and the account.
    [AllowAnonymous]
    [HttpPost("reset-password")]
    [EnableRateLimiting(RateLimiterExtensions.AuthPolicy)]
    public async Task<IActionResult> ResetPassword(ResetPasswordCommand command, CancellationToken cancellationToken)
    {
        await mediator.Send(command, cancellationToken);
        return NoContent();
    }

    [HttpPost("change-password")]
    [Authorize]
    public async Task<IActionResult> ChangePassword(ChangePasswordCommand command, CancellationToken cancellationToken)
    {
        await mediator.Send(command, cancellationToken);
        return NoContent();
    }

    /// <summary>Uploads or replaces the signed-in account's own picture.</summary>
    [HttpPut("me/photo")]
    [Authorize]
    public async Task<IActionResult> SetMyPhoto(IFormFile file, CancellationToken cancellationToken)
    {
        if (file.Length == 0)
        {
            return BadRequest(ApiResponse.Fail("No file was uploaded.", HttpContext.TraceIdentifier));
        }

        if (file.Length > fileStorageSettings.Value.MaxFileSizeBytes)
        {
            return BadRequest(ApiResponse.Fail(
                $"Image must be {fileStorageSettings.Value.MaxFileSizeBytes / (1024 * 1024)}MB or smaller.",
                HttpContext.TraceIdentifier));
        }

        // Judged by the file's first bytes; the stored extension comes from what it really is.
        var extension = await MediaUpload.ImageExtensionAsync(file, cancellationToken);
        if (extension is null)
        {
            return BadRequest(ApiResponse.Fail(MediaUpload.ImageRule, HttpContext.TraceIdentifier));
        }


        // Stored under the signed-in user's own id, read from the token.
        var userId = currentUserService.UserId
            ?? throw new UnauthorizedAccessException("User is not authenticated.");

        await using var stream = file.OpenReadStream();
        var url = await fileStorageService.SaveAccountPhotoAsync(
            userId, stream, extension, cancellationToken);

        var result = await mediator.Send(new SetMyAccountPhotoCommand { Url = url }, cancellationToken);
        return Ok(result);
    }

    /// <summary>Corrects the signed-in account's own name and phone number.</summary>
    [HttpPut("me")]
    [Authorize]
    public async Task<IActionResult> UpdateMyAccount(
        UpdateMyAccountCommand command,
        CancellationToken cancellationToken)
    {
        var result = await mediator.Send(command, cancellationToken);
        return Ok(result);
    }

    /// <summary>
    /// Deletes the signed-in account (asks for the password again). A POST rather than a DELETE with a
    /// body, which some clients and proxies drop.
    /// </summary>
    [HttpPost("me/delete")]
    [Authorize]
    [EnableRateLimiting(RateLimiterExtensions.AuthPolicy)]
    public async Task<IActionResult> DeleteMyAccount(DeleteMyAccountCommand command, CancellationToken cancellationToken)
    {
        await mediator.Send(command, cancellationToken);
        return NoContent();
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<IActionResult> GetCurrentUser(CancellationToken cancellationToken)
    {
        var result = await mediator.Send(new GetCurrentUserQuery(), cancellationToken);
        return Ok(result);
    }

    /// <summary>The account's mobile, whether it is confirmed, and whether the check is on.</summary>
    [HttpGet("me/phone")]
    [Authorize]
    public async Task<IActionResult> GetMyPhone(CancellationToken cancellationToken)
        => Ok(await mediator.Send(new GetMyPhoneQuery(), cancellationToken));

    /// <summary>Sends a code to confirm the account's mobile, or a new number it is changing to.</summary>
    [HttpPost("me/phone/send-code")]
    [Authorize]
    [EnableRateLimiting(RateLimiterExtensions.AuthPolicy)]
    public async Task<IActionResult> SendMyPhoneCode(SendMyPhoneCodeCommand command, CancellationToken cancellationToken)
        => Ok(await mediator.Send(command, cancellationToken));

    /// <summary>Checks the code; right, and the number is the account's confirmed mobile.</summary>
    [HttpPost("me/phone/verify")]
    [Authorize]
    [EnableRateLimiting(RateLimiterExtensions.AuthPolicy)]
    public async Task<IActionResult> VerifyMyPhone(VerifyMyPhoneCommand command, CancellationToken cancellationToken)
        => Ok(await mediator.Send(command, cancellationToken));

    private string? GetIpAddress() => HttpContext.Connection.RemoteIpAddress?.ToString();
}
