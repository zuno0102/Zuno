using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Zuno.Application.Common.Interfaces;
using Zuno.Application.Modules.Authentication.DTOs;
using Zuno.Domain.Entities;
using Zuno.Domain.Exceptions;

namespace Zuno.Application.Modules.Authentication.PhoneCheck;

/// <summary>The signed-in account's mobile and whether it is confirmed.</summary>
public class MyPhoneDto
{
    public string? Phone { get; set; }

    public bool Confirmed { get; set; }

    /// <summary>Whether the mobile check is on at all; off, the app asks nothing.</summary>
    public bool CheckOn { get; set; }
}

public class GetMyPhoneQuery : IRequest<MyPhoneDto>;

/// <summary>Sends a code to confirm the account's mobile, or to a new number it is changing to.</summary>
public class SendMyPhoneCodeCommand : IRequest<PhoneCodeSentDto>
{
    public string Phone { get; set; } = string.Empty;
}

/// <summary>Checks the code; right, and the number becomes the account's confirmed mobile.</summary>
public class VerifyMyPhoneCommand : IRequest<UserDto>
{
    public string Phone { get; set; } = string.Empty;

    public string Code { get; set; } = string.Empty;

    /// <summary>Google's proof, in place of <see cref="Code"/>, when the code was sent by Firebase.</summary>
    public string? FirebaseIdToken { get; set; }
}

public static class MyPhoneMessages
{
    public const string NotAMobile = "Enter a valid 10-digit mobile number.";

    public const string Taken = "That mobile number is already used by another account.";

    public const string Off = "Mobile codes aren't in use right now.";
}

public class SendMyPhoneCodeCommandValidator : AbstractValidator<SendMyPhoneCodeCommand>
{
    public SendMyPhoneCodeCommandValidator()
    {
        RuleFor(x => x.Phone).Must(p => PhoneCodes.Normalize(p) is not null).WithMessage(MyPhoneMessages.NotAMobile);
    }
}

public class VerifyMyPhoneCommandValidator : AbstractValidator<VerifyMyPhoneCommand>
{
    public VerifyMyPhoneCommandValidator()
    {
        RuleFor(x => x.Phone).Must(p => PhoneCodes.Normalize(p) is not null).WithMessage(MyPhoneMessages.NotAMobile);
    }
}

public class MyPhoneHandlers(
    ICurrentUserService currentUser,
    IApplicationDbContext dbContext,
    IDateTimeProvider clock,
    PhoneCodes phoneCodes) :
    IRequestHandler<GetMyPhoneQuery, MyPhoneDto>,
    IRequestHandler<SendMyPhoneCodeCommand, PhoneCodeSentDto>,
    IRequestHandler<VerifyMyPhoneCommand, UserDto>
{
    public async Task<MyPhoneDto> Handle(GetMyPhoneQuery request, CancellationToken cancellationToken)
    {
        var user = await LoadAsync(cancellationToken);
        return new MyPhoneDto { Phone = user.PhoneNumber, Confirmed = user.PhoneNumberConfirmed, CheckOn = phoneCodes.IsOn };
    }

    public async Task<PhoneCodeSentDto> Handle(SendMyPhoneCodeCommand request, CancellationToken cancellationToken)
    {
        if (!phoneCodes.IsOn)
        {
            throw new DomainException(MyPhoneMessages.Off);
        }

        var user = await LoadAsync(cancellationToken);
        var phone = PhoneCodes.Normalize(request.Phone)!;

        if (user.PhoneNumberConfirmed && user.PhoneNumber == phone)
        {
            return new PhoneCodeSentDto { Phone = phone, AlreadyVerified = true };
        }

        // Checked before an SMS is spent: a number another account signs in with can't be taken over.
        await EnsureFreeAsync(user.Id, phone, cancellationToken);

        return await phoneCodes.SendAsync(PhoneVerificationFields.AccountOwner(user.Id), phone, cancellationToken);
    }

    public async Task<UserDto> Handle(VerifyMyPhoneCommand request, CancellationToken cancellationToken)
    {
        if (!phoneCodes.IsOn)
        {
            throw new DomainException(MyPhoneMessages.Off);
        }

        var user = await LoadAsync(cancellationToken);
        var phone = PhoneCodes.Normalize(request.Phone)!;

        if (user.PhoneNumberConfirmed && user.PhoneNumber == phone)
        {
            return user.ToDto();
        }

        await phoneCodes.CheckAsync(
            PhoneVerificationFields.AccountOwner(user.Id), phone, request.Code, request.FirebaseIdToken, cancellationToken);

        // Checked again: another account may have taken the number since the code was sent.
        await EnsureFreeAsync(user.Id, phone, cancellationToken);

        user.PhoneNumber = phone;
        user.PhoneNumberConfirmed = true;
        user.ModifiedDate = clock.UtcNow;
        await dbContext.SaveChangesAsync(cancellationToken);
        return user.ToDto();
    }

    private async Task<User> LoadAsync(CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new UnauthorizedAccessException("User is not authenticated.");

        // Role included because the reply maps through UserDto, which reads its name.
        return await dbContext.Users
            .Include(u => u.Role)
            .FirstOrDefaultAsync(u => u.Id == userId, cancellationToken)
            ?? throw new EntityNotFoundException("User", userId);
    }

    private async Task EnsureFreeAsync(Guid userId, string phone, CancellationToken cancellationToken)
    {
        var taken = await dbContext.Users.AnyAsync(u => u.PhoneNumber == phone && u.Id != userId, cancellationToken);
        if (taken)
        {
            throw new DomainException(MyPhoneMessages.Taken);
        }
    }
}
