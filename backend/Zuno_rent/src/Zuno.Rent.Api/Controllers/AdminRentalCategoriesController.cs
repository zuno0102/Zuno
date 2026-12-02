using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Zuno.Rent.Api.Common;
using Zuno.Rent.Application.Admin;

namespace Zuno.Rent.Api.Controllers;

/// <summary>The Super Admin's rent categories and sub-categories: add, rename, reorder, switch off.</summary>
[ApiController]
[Route("api/v1/admin/rental-categories")]
[Authorize(Policy = RentPolicies.SuperAdmin)]
public class AdminRentalCategoriesController(ISender mediator) : ControllerBase
{
    /// <summary>Every category, on or off, with every sub-category.</summary>
    [HttpGet]
    public async Task<IActionResult> GetAll(CancellationToken cancellationToken) =>
        Ok(await mediator.Send(new GetAdminRentalCategoriesQuery(), cancellationToken));

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateRentalCategoryCommand command, CancellationToken cancellationToken) =>
        Ok(await mediator.Send(command, cancellationToken));

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateRentalCategoryCommand command, CancellationToken cancellationToken)
    {
        command.Id = id;
        return Ok(await mediator.Send(command, cancellationToken));
    }

    [HttpPost("{categoryId:guid}/sub-categories")]
    public async Task<IActionResult> CreateSubCategory(
        Guid categoryId, [FromBody] CreateRentalSubCategoryCommand command, CancellationToken cancellationToken)
    {
        command.CategoryId = categoryId;
        return Ok(await mediator.Send(command, cancellationToken));
    }

    [HttpPut("{categoryId:guid}/sub-categories/{id:guid}")]
    public async Task<IActionResult> UpdateSubCategory(
        Guid categoryId, Guid id, [FromBody] UpdateRentalSubCategoryCommand command, CancellationToken cancellationToken)
    {
        command.CategoryId = categoryId;
        command.Id = id;
        return Ok(await mediator.Send(command, cancellationToken));
    }
}
