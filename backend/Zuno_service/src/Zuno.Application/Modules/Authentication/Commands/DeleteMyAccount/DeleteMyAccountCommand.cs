using FluentValidation;
using MediatR;

namespace Zuno.Application.Modules.Authentication.Commands.DeleteMyAccount;

/// <summary>
/// Deletes the signed-in account: the person's details are removed or anonymised, and what the law
/// says must be kept (bookings, payments, wages) stays with no name on it.
/// </summary>
public class DeleteMyAccountCommand : IRequest
{
    /// <summary>The current password, asked again so a phone left signed in can't delete the account.</summary>
    public string Password { get; set; } = string.Empty;

    /// <summary>The person ticked that they understand it can't be undone.</summary>
    public bool Confirm { get; set; }
}

public class DeleteMyAccountCommandValidator : AbstractValidator<DeleteMyAccountCommand>
{
    public DeleteMyAccountCommandValidator()
    {
        RuleFor(x => x.Password).NotEmpty().WithMessage("Enter your password to delete your account.");
        RuleFor(x => x.Confirm).Equal(true).WithMessage("Confirm that you want to delete your account.");
    }
}

/// <summary>What is said when an account can't be deleted yet, naming what to finish first.</summary>
public static class DeleteAccountMessages
{
    public const string WrongPassword = "That password is wrong. Check it and try again.";

    public const string Admin = "A Super Admin account can't be deleted from the app.";

    public static string OpenBookingsAsBusiness(int count) =>
        $"You have {Count(count, "open booking")}. Finish or cancel them before deleting your account.";

    public static string WagesOwed(int count) =>
        $"You still have {Count(count, "worker wage")} to pay or settle. Settle them before deleting your account.";

    public static string OpenBookingsAsCustomer(int count) =>
        $"You have {Count(count, "booking")} in progress. Cancel them or wait until they're done before deleting your account.";

    public static string UpcomingJobs(int count) =>
        $"You're on {Count(count, "upcoming job")}. Finish them, or ask the business to take you off, before deleting your account.";

    public static string WagesDue(int count) =>
        $"You have wages from {Count(count, "job")} not settled yet. Wait until they're paid before deleting your account.";

    private static string Count(int count, string thing) => count == 1 ? $"1 {thing}" : $"{count} {thing}s";
}
