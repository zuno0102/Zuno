using MediatR;
using Zuno.Application.Modules.Admin.DTOs;

namespace Zuno.Application.Modules.Admin.Queries.GetBusinessesForReview;

/// <param name="Status">
/// Pending, Verified or Rejected (the approval state); or Active, Inactive, Paid or Free (approved
/// businesses by use and plan); All or null for every business.
/// </param>
/// <param name="Search">Part of the business name, owner's name, email or mobile.</param>
public record GetBusinessesForReviewQuery(string? Status = null, string? Search = null)
    : IRequest<List<BusinessReviewDto>>;

/// <summary>The extra filters the admin console offers, beyond the approval states.</summary>
public static class BusinessListFilters
{
    public const string Active = "active";
    public const string Inactive = "inactive";
    public const string Paid = "paid";
    public const string Free = "free";
    public const string All = "all";
}
