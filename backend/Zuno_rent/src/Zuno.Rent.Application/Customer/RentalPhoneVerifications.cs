using System.Security.Cryptography;
using System.Text;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Zuno.Rent.Application.Common;
using Zuno.Rent.Application.Orders;
using Zuno.Rent.Domain.Entities;
using Zuno.Rent.Domain.Exceptions;

namespace Zuno.Rent.Application.Customer;

/// <summary>Sends a one-time code to the customer's mobile, so they can book rent items with it.</summary>
public class SendRentalPhoneCodeCommand : IRequest<RentalPhoneCodeSentDto>
{
    public string Phone { get; set; } = string.Empty;
}

/// <summary>Checks the code the customer typed; right, and the number is theirs for every later booking.</summary>
public class VerifyRentalPhoneCodeCommand : IRequest<RentalPhoneDto>
{
    public string Phone { get; set; } = string.Empty;

    public string Code { get; set; } = string.Empty;

    /// <summary>Google's proof, in place of <see cref="Code"/>, when the code was sent by Firebase.</summary>
    public string? FirebaseIdToken { get; set; }
}

/// <summary>The customer's most recently verified mobile, for the booking form to start with.</summary>
public class GetRentalPhoneQuery : IRequest<RentalPhoneDto>;

public class RentalPhoneCodeSentDto
{
    public string Phone { get; set; } = string.Empty;

    /// <summary>The number was already verified: no code was sent, and none is needed.</summary>
    public bool AlreadyVerified { get; set; }

    public int ExpiresInSeconds { get; set; }

    public int ResendInSeconds { get; set; }

    /// <summary>The code itself — only while no SMS is really sent, so it can be tried in the app.</summary>
    public string? TestCode { get; set; }

    /// <summary>
    /// Who sends the code: <c>sms</c>, this server; <c>firebase</c>, nothing was sent here and the app
    /// has Google send and check it, then hands back Google's proof.
    /// </summary>
    public string Provider { get; set; } = RentalPhoneProviders.Sms;
}

public static class RentalPhoneProviders
{
    public const string Sms = "sms";

    public const string Firebase = "firebase";
}

public class RentalPhoneDto
{
    /// <summary>The verified 10 digits; null when the customer has none yet.</summary>
    public string? Phone { get; set; }

    public bool IsVerified { get; set; }
}

/// <summary>The customer's wording for the mobile rules; the business's offline order has its own.</summary>
public static class RentalPhoneMessages
{
    public const string Missing = "Enter your mobile number. If there is no mobile box, update the Zuno app.";

    public const string NotVerified = "Verify your mobile number with the code we send before booking.";

    public const string OtherNumber = "That code confirmed a different mobile number. Check the number and try again.";
}

public class SendRentalPhoneCodeCommandValidator : AbstractValidator<SendRentalPhoneCodeCommand>
{
    public SendRentalPhoneCodeCommandValidator()
    {
        RuleFor(x => x.Phone).Cascade(CascadeMode.Stop)
            .Must(phone => !string.IsNullOrWhiteSpace(phone)).WithMessage(RentalPhoneMessages.Missing)
            .Must(phone => RentalPhone.Normalize(phone) is not null).WithMessage(RentalPhone.Hint);
    }
}

public class VerifyRentalPhoneCodeCommandValidator : AbstractValidator<VerifyRentalPhoneCodeCommand>
{
    public VerifyRentalPhoneCodeCommandValidator()
    {
        RuleFor(x => x.Phone)
            .Must(phone => RentalPhone.Normalize(phone) is not null).WithMessage(RentalPhone.Hint);
        // A typed code, unless Google's proof stands in for it.
        RuleFor(x => x.Code)
            .Must(code => !string.IsNullOrWhiteSpace(code) && code.Trim().All(char.IsAsciiDigit))
            .When(x => string.IsNullOrWhiteSpace(x.FirebaseIdToken))
            .WithMessage("Enter the code we sent.");
    }
}

public class RentalPhoneVerificationHandlers(
    ICurrentUser currentUser,
    IRentDbContext dbContext,
    IPhoneOtpSender sender,
    IOptions<PhoneOtpSettings> settings,
    TimeProvider clock,
    IServiceDirectory directory,
    IFirebasePhoneProof firebase) :
    IRequestHandler<SendRentalPhoneCodeCommand, RentalPhoneCodeSentDto>,
    IRequestHandler<VerifyRentalPhoneCodeCommand, RentalPhoneDto>,
    IRequestHandler<GetRentalPhoneQuery, RentalPhoneDto>
{
    private static readonly TimeSpan SendWindow = TimeSpan.FromHours(1);

    private const string Busy = "Another request for this number came in at the same time. Try again.";

    public async Task<RentalPhoneCodeSentDto> Handle(SendRentalPhoneCodeCommand request, CancellationToken cancellationToken)
    {
        var customerId = currentUser.OwnerId();
        var phone = RentalPhone.Normalize(request.Phone)!;
        var limits = settings.Value;
        var now = clock.GetUtcNow();

        var row = await dbContext.RentalPhoneVerifications
            .FirstOrDefaultAsync(v => v.CustomerUserId == customerId && v.Phone == phone, cancellationToken);

        if (row?.VerifiedAt is not null)
        {
            return new RentalPhoneCodeSentDto { Phone = phone, AlreadyVerified = true };
        }

        // The account's own mobile, already checked with a code when it was confirmed on Zuno: a
        // second code for the same number proves nothing more, and costs the customer a step and an SMS.
        if (await AccountConfirmedPhoneAsync(cancellationToken) == phone)
        {
            await MarkVerifiedAsync(row, customerId, phone, now, cancellationToken);
            return new RentalPhoneCodeSentDto { Phone = phone, AlreadyVerified = true };
        }

        // Google sends the code from the app and keeps its own limits: nothing to send or count here.
        if (limits.Mode == PhoneOtpModes.Firebase)
        {
            return new RentalPhoneCodeSentDto
            {
                Phone = phone,
                Provider = RentalPhoneProviders.Firebase,
                ExpiresInSeconds = limits.FirebaseProofMinutes * 60,
                ResendInSeconds = limits.ResendSeconds,
            };
        }

        if (row?.LastSentAt is { } lastSent && now < lastSent.AddSeconds(limits.ResendSeconds))
        {
            var wait = (int)Math.Ceiling((lastSent.AddSeconds(limits.ResendSeconds) - now).TotalSeconds);
            throw new DomainException($"Wait {wait} seconds before asking for a new code.");
        }

        // Every number this customer was sent a code for in the last hour, so cycling numbers does
        // not get round the limit.
        var windowStart = now - SendWindow;
        var sentThisHour = await dbContext.RentalPhoneVerifications
            .Where(v => v.CustomerUserId == customerId && v.SendWindowStartedAt > windowStart)
            .SumAsync(v => v.SendsInWindow, cancellationToken);
        if (sentThisHour >= limits.MaxSendsPerHour)
        {
            throw new DomainException("Too many codes asked for. Try again in an hour.");
        }

        // And every customer together, so many accounts cannot flood one person's phone.
        var sentToNumber = await dbContext.RentalPhoneVerifications
            .Where(v => v.Phone == phone && v.SendWindowStartedAt > windowStart)
            .SumAsync(v => v.SendsInWindow, cancellationToken);
        if (sentToNumber >= limits.MaxSendsPerNumberPerHour)
        {
            throw new DomainException("Too many codes were sent to this number. Try again in an hour.");
        }

        if (row is null)
        {
            row = new RentalPhoneVerification { CustomerUserId = customerId, Phone = phone };
            dbContext.RentalPhoneVerifications.Add(row);
        }

        if (row.SendWindowStartedAt is null || row.SendWindowStartedAt <= windowStart)
        {
            row.SendWindowStartedAt = now;
            row.SendsInWindow = 0;
        }

        var code = NewCode(limits.CodeLength);
        row.CodeHash = Hash(row.Id, code);
        row.CodeExpiresAt = now.AddMinutes(limits.ExpiryMinutes);
        row.Attempts = 0;
        row.LastSentAt = now;
        row.SendsInWindow++;
        row.ConcurrencyStamp = Guid.NewGuid();
        await SaveOnceAsync(cancellationToken);

        await sender.SendAsync(phone, code, cancellationToken);

        return new RentalPhoneCodeSentDto
        {
            Phone = phone,
            ExpiresInSeconds = limits.ExpiryMinutes * 60,
            ResendInSeconds = limits.ResendSeconds,
            TestCode = sender.ShowsCode ? code : null,
        };
    }

    public async Task<RentalPhoneDto> Handle(VerifyRentalPhoneCodeCommand request, CancellationToken cancellationToken)
    {
        var customerId = currentUser.OwnerId();
        var phone = RentalPhone.Normalize(request.Phone)!;
        var now = clock.GetUtcNow();

        var row = await dbContext.RentalPhoneVerifications
            .FirstOrDefaultAsync(v => v.CustomerUserId == customerId && v.Phone == phone, cancellationToken);

        if (row?.VerifiedAt is not null)
        {
            return new RentalPhoneDto { Phone = phone, IsVerified = true };
        }

        if (settings.Value.Mode == PhoneOtpModes.Firebase)
        {
            if (string.IsNullOrWhiteSpace(request.FirebaseIdToken))
            {
                throw new DomainException("Enter the code we sent.");
            }

            // Google's proof names the number the code went to; it must be the one being booked with.
            var proved = await firebase.VerifiedPhoneAsync(request.FirebaseIdToken.Trim(), cancellationToken);
            if (proved != phone)
            {
                throw new DomainException(RentalPhoneMessages.OtherNumber);
            }

            await MarkVerifiedAsync(row, customerId, phone, now, cancellationToken);
            return new RentalPhoneDto { Phone = phone, IsVerified = true };
        }

        if (row?.CodeHash is null || row.CodeExpiresAt is null)
        {
            throw new DomainException("Ask for a code first.");
        }

        if (now > row.CodeExpiresAt)
        {
            throw new DomainException("This code has expired. Ask for a new one.");
        }

        var maxAttempts = settings.Value.MaxAttempts;
        if (row.Attempts >= maxAttempts)
        {
            throw new DomainException("Too many wrong codes. Ask for a new one.");
        }

        // The try is counted — and saved — before the code is looked at. Saving fails for all but one
        // of a burst of guesses sent at once, so a burst gets no more tries than one guess at a time.
        row.Attempts++;
        row.ConcurrencyStamp = Guid.NewGuid();
        await SaveOnceAsync(cancellationToken);

        if (!CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(row.CodeHash),
                Encoding.UTF8.GetBytes(Hash(row.Id, request.Code.Trim()))))
        {
            var left = maxAttempts - row.Attempts;
            throw new DomainException(left > 0
                ? $"That code is not right. {left} {(left == 1 ? "try" : "tries")} left."
                : "That code is not right. Ask for a new one.");
        }

        row.VerifiedAt = now;
        row.CodeHash = null;
        row.CodeExpiresAt = null;
        row.ConcurrencyStamp = Guid.NewGuid();
        await SaveOnceAsync(cancellationToken);
        return new RentalPhoneDto { Phone = phone, IsVerified = true };
    }

    public async Task<RentalPhoneDto> Handle(GetRentalPhoneQuery request, CancellationToken cancellationToken)
    {
        var customerId = currentUser.OwnerId();
        var phone = await dbContext.RentalPhoneVerifications
            .AsNoTracking()
            .Where(v => v.CustomerUserId == customerId && v.VerifiedAt != null)
            .OrderByDescending(v => v.VerifiedAt)
            .Select(v => v.Phone)
            .FirstOrDefaultAsync(cancellationToken);

        // None verified here yet, but the account's mobile is confirmed: that number is the one the
        // booking form starts with, already verified, so the customer books with no code at all.
        if (phone is null && await AccountConfirmedPhoneAsync(cancellationToken) is { } confirmed)
        {
            var row = await dbContext.RentalPhoneVerifications
                .FirstOrDefaultAsync(v => v.CustomerUserId == customerId && v.Phone == confirmed, cancellationToken);
            await MarkVerifiedAsync(row, customerId, confirmed, clock.GetUtcNow(), cancellationToken);
            phone = confirmed;
        }

        return new RentalPhoneDto { Phone = phone, IsVerified = phone is not null };
    }

    /// <summary>
    /// The account's mobile as 10 digits when Zuno has confirmed it with a code; null when it has not,
    /// or the Service API cannot be reached — then the number is checked here the usual way.
    /// </summary>
    private async Task<string?> AccountConfirmedPhoneAsync(CancellationToken cancellationToken)
    {
        var person = await directory.GetCurrentPersonAsync(cancellationToken);
        return person is { PhoneConfirmed: true, Phone: { } accountPhone } ? RentalPhone.Normalize(accountPhone) : null;
    }

    /// <summary>Records the number as verified for this customer, so every later booking check passes.</summary>
    private async Task MarkVerifiedAsync(
        RentalPhoneVerification? row, Guid customerId, string phone, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (row is null)
        {
            row = new RentalPhoneVerification { CustomerUserId = customerId, Phone = phone };
            dbContext.RentalPhoneVerifications.Add(row);
        }

        row.VerifiedAt = now;
        row.CodeHash = null;
        row.CodeExpiresAt = null;
        row.ConcurrencyStamp = Guid.NewGuid();
        await SaveOnceAsync(cancellationToken);
    }

    /// <summary>Whether this customer verified this number — the check every app booking passes.</summary>
    public static Task<bool> IsVerifiedAsync(
        IRentDbContext dbContext, Guid customerId, string phone, CancellationToken cancellationToken) =>
        dbContext.RentalPhoneVerifications.AnyAsync(
            v => v.CustomerUserId == customerId && v.Phone == phone && v.VerifiedAt != null,
            cancellationToken);

    /// <summary>
    /// Saves, turning away a request that lost a race with another for the same row — a second new
    /// row for the same number, or a count another request changed first — instead of letting it
    /// through or failing with a server error.
    /// </summary>
    private async Task SaveOnceAsync(CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            throw new DomainException(Busy);
        }
    }

    private static string NewCode(int length)
    {
        var code = new StringBuilder(length);
        for (var i = 0; i < length; i++)
        {
            code.Append((char)('0' + RandomNumberGenerator.GetInt32(10)));
        }

        return code.ToString();
    }

    /// <summary>Salted with the row's id, so the same code on two rows never hashes alike.</summary>
    private static string Hash(Guid rowId, string code) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{rowId:N}:{code}")));
}
