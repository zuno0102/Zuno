using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Zuno.Application.Common.Interfaces;
using Zuno.Domain.Entities;
using Zuno.Domain.Exceptions;

namespace Zuno.Application.Modules.Business.Common;

/// <summary>
/// Finds the worker a business typed into an invite: by email or mobile number, the way they
/// signed up. Shared by the three ways to invite someone (to the workers list, to a job, for a
/// new date), so each says the same thing when the person can't be invited.
/// </summary>
/// <remarks>
/// Every refusal is a <see cref="DomainException"/> with a sentence the business can act on.
/// The app shows the message as it comes, so it must never be an internal one such as
/// "Entity WorkerProfile with key ... was not found".
/// </remarks>
public static partial class WorkerInviteLookup
{
    /// <summary>For an invite to a job: someone without a worker account can still be recorded.</summary>
    public const string HiredOfflineHint = "Or record them under \"Hired offline\" instead.";

    /// <summary>The worker's profile, with its user, for <paramref name="identifier"/>.</summary>
    /// <param name="inviterUserId">The business owner sending the invite.</param>
    /// <param name="notFoundHint">Added after the "no one signed up" message, for a way round it.</param>
    public static async Task<WorkerProfile> FindAsync(
        IApplicationDbContext dbContext,
        Guid inviterUserId,
        string identifier,
        CancellationToken cancellationToken,
        string? notFoundHint = null)
    {
        var typed = identifier.Trim();
        var email = typed.Contains('@') ? typed.ToLowerInvariant() : null;
        var phone = email is null ? MobileDigits(typed) : null;

        if (email is null && phone is null)
        {
            throw new DomainException(
                $"\"{typed}\" is not an email or a mobile number. Enter the email or the 10-digit " +
                "mobile number the worker signed up with.");
        }

        // Emails match whatever their case; a mobile matches as its 10 digits or with +91.
        var withPlus = "+91" + phone;
        var user = email is not null
            ? await dbContext.Users.FirstOrDefaultAsync(
                u => u.Email != null && u.Email.ToLower() == email, cancellationToken)
            : await dbContext.Users.FirstOrDefaultAsync(
                u => u.PhoneNumber == phone || u.PhoneNumber == withPlus, cancellationToken);

        if (user is null)
        {
            var message = $"No one has signed up on Zuno with {typed}. Check it, or ask them to " +
                "sign up as a worker and then invite them again.";
            throw new DomainException(notFoundHint is null ? message : $"{message} {notFoundHint}");
        }

        if (user.Id == inviterUserId)
        {
            throw new DomainException(
                "That is your own account. Enter the email or mobile number of the worker you want to invite.");
        }

        // The role is not named: the business only needs to know this account can't take work.
        return await dbContext.WorkerProfiles
                .Include(wp => wp.User)
                .FirstOrDefaultAsync(wp => wp.UserId == user.Id, cancellationToken)
            ?? throw new DomainException(
                $"{typed} is signed up on Zuno, but not as a worker, so they can't be invited. " +
                "Ask them to sign up as a worker.");
    }

    /// <summary>
    /// The 10 digits of an Indian mobile number however it was typed ("98765 43210",
    /// "+91 98765 43210", "09876543210"), or null. The app reads it the same way
    /// (Validators.indianMobileDigits).
    /// </summary>
    public static string? MobileDigits(string typed)
    {
        var digits = SpacesAndDashes().Replace(typed, string.Empty);
        if (digits.StartsWith("+91", StringComparison.Ordinal))
        {
            digits = digits[3..];
        }
        else if (digits.Length == 12 && digits.StartsWith("91", StringComparison.Ordinal))
        {
            digits = digits[2..];
        }
        else if (digits.Length == 11 && digits.StartsWith('0'))
        {
            digits = digits[1..];
        }

        return IndianMobile().IsMatch(digits) ? digits : null;
    }

    [GeneratedRegex(@"[\s-]")]
    private static partial Regex SpacesAndDashes();

    [GeneratedRegex(@"^[6-9]\d{9}$")]
    private static partial Regex IndianMobile();
}
