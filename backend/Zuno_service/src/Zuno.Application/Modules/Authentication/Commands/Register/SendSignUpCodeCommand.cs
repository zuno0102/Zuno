using MediatR;
using Zuno.Application.Common.Interfaces;
using Zuno.Application.Modules.Authentication.PhoneCheck;
using Zuno.Domain.Entities;

namespace Zuno.Application.Modules.Authentication.Commands.Register;

/// <summary>
/// Sends the sign-up code to the form's mobile. Carries the whole form, so it is checked by the same
/// rules as creating the account: an SMS is only spent on a form that would be accepted.
/// </summary>
public class SendSignUpCodeCommand : IRequest<PhoneCodeSentDto>, IRegistrationFields
{
    public string? Email { get; set; }

    public string? PhoneNumber { get; set; }

    public string Password { get; set; } = string.Empty;

    public string FirstName { get; set; } = string.Empty;

    public string LastName { get; set; } = string.Empty;

    public string Role { get; set; } = string.Empty;
}

public class SendSignUpCodeCommandValidator(IUserRepository userRepository)
    : RegistrationFieldsValidator<SendSignUpCodeCommand>(userRepository);

public class SendSignUpCodeCommandHandler(PhoneCodes phoneCodes)
    : IRequestHandler<SendSignUpCodeCommand, PhoneCodeSentDto>
{
    public Task<PhoneCodeSentDto> Handle(SendSignUpCodeCommand request, CancellationToken cancellationToken)
    {
        if (!phoneCodes.IsOn)
        {
            return Task.FromResult(new PhoneCodeSentDto { Required = false, Phone = request.PhoneNumber! });
        }

        return phoneCodes.SendAsync(PhoneVerificationFields.SignUpOwner, request.PhoneNumber!, cancellationToken);
    }
}
