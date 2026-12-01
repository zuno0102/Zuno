using FluentValidation;
using Zuno.Application.Common.Interfaces;
using Zuno.Application.Modules.Authentication.Validators;
using Zuno.Domain.Enums;

namespace Zuno.Application.Modules.Authentication.Commands.Register;

/// <summary>What a new account is made from: the sign-up form.</summary>
public interface IRegistrationFields
{
    string? Email { get; }

    string? PhoneNumber { get; }

    string Password { get; }

    string FirstName { get; }

    string LastName { get; }

    string Role { get; }
}

/// <summary>
/// The sign-up form's rules, shared by sending the mobile code and creating the account, so a form
/// that would be refused at the end is refused before an SMS is spent on it.
/// </summary>
public abstract class RegistrationFieldsValidator<T> : AbstractValidator<T>
    where T : IRegistrationFields
{
    private static readonly string[] SelfRegistrableRoles =
    [
        nameof(UserRoleType.Customer),
        nameof(UserRoleType.BusinessOwner),
        nameof(UserRoleType.Worker),
    ];

    protected RegistrationFieldsValidator(IUserRepository userRepository)
    {
        When(x => !string.IsNullOrWhiteSpace(x.Email), () =>
        {
            RuleFor(x => x.Email!)
                .EmailAddress().WithMessage("Email is not a valid email address.")
                .MustAsync(async (email, cancellationToken) =>
                    !await userRepository.ExistsByEmailAsync(email, cancellationToken))
                .WithMessage("An account with this email already exists.");
        });

        // Every account has a mobile number; the email is optional.
        RuleFor(x => x.PhoneNumber)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Mobile number is required.")
            .Matches(@"^[6-9]\d{9}$").WithMessage("PhoneNumber must be a valid 10-digit Indian mobile number.")
            .MustAsync(async (phoneNumber, cancellationToken) =>
                !await userRepository.ExistsByPhoneNumberAsync(phoneNumber!, cancellationToken))
            .WithMessage("An account with this phone number already exists.");

        RuleFor(x => x.Password).MustBeAStrongPassword();

        RuleFor(x => x.FirstName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.LastName).NotEmpty().MaximumLength(100);

        RuleFor(x => x.Role)
            .NotEmpty()
            .Must(role => SelfRegistrableRoles.Contains(role, StringComparer.OrdinalIgnoreCase))
            .WithMessage($"Role must be one of: {string.Join(", ", SelfRegistrableRoles)}.");
    }
}

public class RegisterUserCommandValidator(IUserRepository userRepository)
    : RegistrationFieldsValidator<RegisterUserCommand>(userRepository);
