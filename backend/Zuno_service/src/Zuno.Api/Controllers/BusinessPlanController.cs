using Asp.Versioning;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Zuno.Api.Authorization;
using Zuno.Application.Modules.BusinessPlans;
using Zuno.Domain.Enums;

namespace Zuno.Api.Controllers;

/// <summary>The business's plan: Basic or paid, what it uses in each area, and buying a plan.</summary>
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/business/plan")]
[Authorize(Policy = AuthorizationPolicyNames.RequireBusinessOwnerRole)]
public class BusinessPlanController(ISender mediator) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken cancellationToken) =>
        Ok(await mediator.Send(new GetMyBusinessPlanQuery(), cancellationToken));

    /// <summary>Starts buying a plan; answers the Razorpay order to pay.</summary>
    [HttpPost("purchase")]
    public async Task<IActionResult> Purchase([FromBody] PurchaseRequest request, CancellationToken cancellationToken) =>
        Ok(await mediator.Send(new StartPlanPurchaseCommand(request.PlanId), cancellationToken));

    /// <summary>Confirms the payment with Razorpay's signature; the plan then runs.</summary>
    [HttpPost("purchase/{id:guid}/confirm")]
    public async Task<IActionResult> Confirm(Guid id, [FromBody] ConfirmRequest request, CancellationToken cancellationToken) =>
        Ok(await mediator.Send(new ConfirmPlanPurchaseCommand(id, request.ProviderPaymentId, request.Signature), cancellationToken));

    /// <summary>
    /// A plan bought in the Android app (Google Play) or the iPhone app (App Store): the store's receipt
    /// is checked with the store, then the plan runs. The same receipt sent again pays once.
    /// </summary>
    [HttpPost("purchase/store")]
    public async Task<IActionResult> StorePurchase([FromBody] StorePurchaseRequest request, CancellationToken cancellationToken) =>
        Ok(await mediator.Send(
            new ConfirmStorePlanPurchaseCommand(request.PlanId, request.Channel, request.ProductId, request.Token), cancellationToken));

    /// <summary>Asked by the Rent and Marketplace APIs, with the business's own sign-in, before a listing goes live.</summary>
    [HttpPost("can-add")]
    public async Task<IActionResult> CanAdd([FromBody] CanAddRequest request, CancellationToken cancellationToken) =>
        Ok(await mediator.Send(new CheckListingAllowanceQuery(request.Area, request.LiveHere), cancellationToken));

    public record PurchaseRequest(Guid PlanId);

    public record ConfirmRequest(string? ProviderPaymentId, string? Signature);

    /// <summary><see cref="Token"/>: Google's purchase token, or Apple's signed transaction.</summary>
    public record StorePurchaseRequest(Guid PlanId, PaymentChannel Channel, string ProductId, string Token);

    public record CanAddRequest(ListingArea Area, int LiveHere);
}

/// <summary>Super Admin: every price — business plans and full-time hiring post options.</summary>
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/admin/pricing")]
[Authorize(Policy = AuthorizationPolicyNames.RequireSuperAdminRole)]
public class AdminPricingController(ISender mediator) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken cancellationToken) =>
        Ok(await mediator.Send(new GetPricingQuery(), cancellationToken));

    [HttpPut("plans/{id:guid}")]
    public async Task<IActionResult> UpdatePlan(Guid id, [FromBody] PlanRequest request, CancellationToken cancellationToken) =>
        Ok(await mediator.Send(
            new UpdatePlanCommand(id, request.Name, request.Price, request.DurationDays, request.MaxLiveListings, request.IsActive, request.SortOrder,
                request.PlayProductId, request.AppStoreProductId, request.DisplayAppPrice),
            cancellationToken));

    [HttpPost("hiring-plans")]
    public async Task<IActionResult> AddHiringPlan([FromBody] HiringPlanRequest request, CancellationToken cancellationToken) =>
        Ok(await mediator.Send(
            new SaveHiringPlanCommand(null, request.Name, request.Amount, request.ListingDays, request.IsActive, request.SortOrder,
                request.PlayProductId, request.AppStoreProductId, request.DisplayAppPrice),
            cancellationToken));

    [HttpPut("hiring-plans/{id:guid}")]
    public async Task<IActionResult> UpdateHiringPlan(Guid id, [FromBody] HiringPlanRequest request, CancellationToken cancellationToken) =>
        Ok(await mediator.Send(
            new SaveHiringPlanCommand(id, request.Name, request.Amount, request.ListingDays, request.IsActive, request.SortOrder,
                request.PlayProductId, request.AppStoreProductId, request.DisplayAppPrice),
            cancellationToken));

    /// <summary>Gives a business a plan for some days, free (test accounts, a business being helped).</summary>
    [HttpPost("give")]
    public async Task<IActionResult> GivePlan([FromBody] GivePlanRequest request, CancellationToken cancellationToken) =>
        Ok(await mediator.Send(new GivePlanCommand(request.BusinessId, request.PlanId, request.Days), cancellationToken));

    public record GivePlanRequest(Guid BusinessId, Guid PlanId, int Days);

    public record PlanRequest(
        string Name, decimal Price, int? DurationDays, int? MaxLiveListings, bool IsActive, short SortOrder,
        string? PlayProductId = null, string? AppStoreProductId = null, string? DisplayAppPrice = null);

    public record HiringPlanRequest(
        string Name, decimal Amount, int ListingDays, bool IsActive, short SortOrder,
        string? PlayProductId = null, string? AppStoreProductId = null, string? DisplayAppPrice = null);
}

/// <summary>
/// Apple's App Store Server Notifications (V2): the address set in App Store Connect. Anonymous,
/// because Apple calls it; every notification is a JWS signed through Apple's root and checked as
/// such, so a forged one is refused. A refund or revocation takes back what the purchase bought.
/// </summary>
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/stores/apple/notifications")]
[AllowAnonymous]
public class AppStoreNotificationsController(ISender mediator) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Receive([FromBody] AppleNotification notification, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(notification.SignedPayload))
        {
            return BadRequest();
        }

        await mediator.Send(new AppStoreNotificationCommand(notification.SignedPayload), cancellationToken);

        // 200 tells Apple it arrived; Apple retries anything else.
        return Ok();
    }

    public record AppleNotification(string? SignedPayload);
}
