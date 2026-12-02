using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Zuno.Application.Common.Interfaces;
using Zuno.Application.Common.Settings;
using Zuno.Domain.Entities;
using Zuno.Domain.Exceptions;

namespace Zuno.Application.Modules.Authentication.PhoneCheck;

/// <summary>What the app is told after asking for a code.</summary>
public class PhoneCodeSentDto
{
    /// <summary>False when the check is off: nothing was sent and none is needed.</summary>
    public bool Required { get; set; } = true;

    public string Phone { get; set; } = string.Empty;

    /// <summary>The number is already confirmed: no code was sent, and none is needed.</summary>
    public bool AlreadyVerified { get; set; }

    public int ExpiresInSeconds { get; set; }

    public int ResendInSeconds { get; set; }

    /// <summary>The code itself, only while no SMS is really sent (local runs).</summary>
    public string? TestCode { get; set; }

    /// <summary>
    /// Who sends the code: <c>sms</c>, this server; <c>firebase</c>, nothing was sent here and the app
    /// has Google send and check it, then hands back Google's proof.
    /// </summary>
    public string Provider { get; set; } = PhoneCodeProviders.Sms;
}

public static class PhoneCodeProviders
{
    public const string Sms = "sms";

    public const string Firebase = "firebase";
}

/// <summary>
/// Sends and checks the one-time codes, for sign-up and for a signed-in account alike. The person's
/// words for every refusal live here, so both places say the same thing.
/// </summary>
public class PhoneCodes(
    IApplicationDbContext dbContext,
    IPhoneOtpSender sender,
    IOptions<PhoneOtpSettings> settings,
    IDateTimeProvider clock,
    IFirebasePhoneProof firebase)
{
    public const string CodeMissing = "Enter the 6-digit code we sent to your mobile.";

    private const string Busy = "Another request for this number came in at the same time. Try again.";

    private static readonly TimeSpan SendWindow = TimeSpan.FromHours(1);

    /// <summary>India's offset: the time a person is told to come back.</summary>
    private static readonly TimeSpan IndiaOffset = TimeSpan.FromMinutes(330);

    public bool IsOn => settings.Value.IsOn;

    private bool ByFirebase => settings.Value.Mode == PhoneOtpModes.Firebase;

    public const string OtherNumber = "That code confirmed a different mobile number. Check the number and try again.";

    /// <summary>
    /// Sends a new code to <paramref name="phone"/> for <paramref name="ownerKey"/>. The per-account
    /// hourly limit only applies to an account; before sign-up the per-number limit and the request
    /// rate limiter do that job.
    /// </summary>
    public async Task<PhoneCodeSentDto> SendAsync(string ownerKey, string phone, CancellationToken cancellationToken)
    {
        var limits = settings.Value;

        // Google sends the code, and keeps its own limits per number and per phone: nothing to send
        // or count here.
        if (ByFirebase)
        {
            return new PhoneCodeSentDto
            {
                Phone = phone,
                Provider = PhoneCodeProviders.Firebase,
                ExpiresInSeconds = limits.FirebaseProofMinutes * 60,
                ResendInSeconds = limits.ResendSeconds,
            };
        }

        var now = clock.UtcNow;

        var row = await dbContext.PhoneVerifications
            .FirstOrDefaultAsync(v => v.OwnerKey == ownerKey && v.Phone == phone, cancellationToken);

        if (row?.LastSentAt is { } lastSent && now < lastSent.AddSeconds(limits.ResendSeconds))
        {
            var wait = (int)Math.Ceiling((lastSent.AddSeconds(limits.ResendSeconds) - now).TotalSeconds);
            throw new DomainException($"Wait {wait} seconds before asking for a new code.");
        }

        var windowStart = now - SendWindow;
        if (ownerKey != PhoneVerificationFields.SignUpOwner)
        {
            // Every number this account was sent a code for, so cycling numbers doesn't get round it.
            var recent = await dbContext.PhoneVerifications
                .Where(v => v.OwnerKey == ownerKey && v.SendWindowStartedAt > windowStart)
                .Select(v => new { v.SendsInWindow, v.SendWindowStartedAt })
                .ToListAsync(cancellationToken);
            if (recent.Sum(v => v.SendsInWindow) >= limits.MaxSendsPerHour)
            {
                var after = recent.Min(v => v.SendWindowStartedAt)!.Value + SendWindow;
                throw new DomainException(
                    $"You've asked for {limits.MaxSendsPerHour} codes this hour. Try again after {IndiaTime(after)}.");
            }
        }

        // Every owner together, so many sign-ups or accounts can't flood one person's phone.
        var sentToNumber = await dbContext.PhoneVerifications
            .Where(v => v.Phone == phone && v.SendWindowStartedAt > windowStart)
            .SumAsync(v => v.SendsInWindow, cancellationToken);
        if (sentToNumber >= limits.MaxSendsPerNumberPerHour)
        {
            throw new DomainException("Too many codes were sent to this number. Try again in an hour.");
        }

        if (row is null)
        {
            row = new PhoneVerification { OwnerKey = ownerKey, Phone = phone };
            dbContext.PhoneVerifications.Add(row);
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
        await SaveOnceAsync(cancellationToken);

        await sender.SendAsync(phone, code, cancellationToken);

        return new PhoneCodeSentDto
        {
            Phone = phone,
            ExpiresInSeconds = limits.ExpiryMinutes * 60,
            ResendInSeconds = limits.ResendSeconds,
            TestCode = sender.ShowsCode ? code : null,
        };
    }

    /// <summary>
    /// Checks <paramref name="code"/>. The try is counted and saved before the code is looked at; a
    /// right code is used up, but not saved here, so the caller saves it together with what the code
    /// was for (the new account, or the confirmed number) and a failure there leaves nothing half done.
    /// </summary>
    public async Task CheckAsync(
        string ownerKey, string phone, string? code, string? firebaseIdToken, CancellationToken cancellationToken)
    {
        if (ByFirebase)
        {
            if (string.IsNullOrWhiteSpace(firebaseIdToken))
            {
                throw new DomainException(CodeMissing);
            }

            // Google's proof names the number the code went to; it must be the one being confirmed.
            var proved = await firebase.VerifiedPhoneAsync(firebaseIdToken.Trim(), cancellationToken);
            if (proved != phone)
            {
                throw new DomainException(OtherNumber);
            }

            return;
        }

        var typed = code?.Trim();
        if (string.IsNullOrEmpty(typed))
        {
            throw new DomainException(CodeMissing);
        }

        var now = clock.UtcNow;
        var row = await dbContext.PhoneVerifications
            .FirstOrDefaultAsync(v => v.OwnerKey == ownerKey && v.Phone == phone, cancellationToken);

        if (row?.CodeHash is null || row.CodeExpiresAt is null)
        {
            throw new DomainException("Tap Resend to get a code.");
        }

        if (now > row.CodeExpiresAt)
        {
            throw new DomainException("That code has expired. Tap Resend for a new one.");
        }

        var maxAttempts = settings.Value.MaxAttempts;
        if (row.Attempts >= maxAttempts)
        {
            throw new DomainException($"{maxAttempts} wrong codes. Tap Resend for a new code.");
        }

        row.Attempts++;
        await SaveOnceAsync(cancellationToken);

        if (!CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(row.CodeHash),
                Encoding.UTF8.GetBytes(Hash(row.Id, typed))))
        {
            var left = maxAttempts - row.Attempts;
            throw new DomainException(left > 0
                ? $"That code is wrong. {left} {(left == 1 ? "try" : "tries")} left."
                : "That code is wrong. Tap Resend for a new code.");
        }

        // Used up: the same code can't be used twice.
        row.CodeHash = null;
        row.CodeExpiresAt = null;
    }

    /// <summary>The 10 digits of an Indian mobile typed any usual way, or null when it isn't one.</summary>
    public static string? Normalize(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
        {
            return null;
        }

        var digits = new string(phone.Where(char.IsAsciiDigit).ToArray());
        if (digits.Length == 12 && digits.StartsWith("91", StringComparison.Ordinal))
        {
            digits = digits[2..];
        }
        else if (digits.Length == 11 && digits[0] == '0')
        {
            digits = digits[1..];
        }

        return digits.Length == 10 && digits[0] is >= '6' and <= '9' ? digits : null;
    }

    private static string IndiaTime(DateTimeOffset at) =>
        at.ToOffset(IndiaOffset).ToString("h:mm tt", CultureInfo.InvariantCulture);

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
