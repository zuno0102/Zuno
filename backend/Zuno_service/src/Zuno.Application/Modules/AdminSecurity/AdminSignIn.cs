using System.Globalization;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Zuno.Application.Common.Interfaces;
using Zuno.Application.Common.Security;
using Zuno.Application.Common.Settings;
using Zuno.Application.Modules.Authentication.Common;
using Zuno.Application.Modules.Authentication.DTOs;
using Zuno.Domain.Entities;
using Zuno.Domain.Enums;
using Zuno.Domain.Exceptions;

namespace Zuno.Application.Modules.AdminSecurity;

/// <summary>
/// The Super Admin's sign-in, which is stricter than everyone else's: a second step with an
/// authenticator-app code, and a lock after fewer wrong tries. Customers, businesses and workers
/// are unchanged.
/// </summary>
public class AdminSignIn(
    IApplicationDbContext dbContext,
    IDateTimeProvider clock,
    IOptions<SecuritySettings> security,
    TwoFactorSecrets secrets,
    IJwtTokenService jwt,
    IOptions<JwtSettings> jwtSettings,
    RefreshTokenFactory refreshTokens,
    IRefreshTokenRepository refreshTokenRepository,
    AdminActionLog log)
{
    public const short MaxWrongPasswords = 3;
    public const short MaxWrongCodes = 5;
    public static readonly TimeSpan Lockout = TimeSpan.FromMinutes(30);
    public static readonly TimeSpan ChallengeLife = TimeSpan.FromMinutes(5);
    public const int RecoveryCodeCount = 10;

    public const string Expired = "This sign-in has expired. Sign in again with your password.";
    public const string WrongCode = "That code is wrong. Check the time on your phone and try again.";
    public const string WrongRecoveryCode = "That backup code is wrong or already used.";

    private static readonly TimeSpan IndiaOffset = TimeSpan.FromMinutes(330);

    public static bool IsSuperAdmin(User user) => user.Role?.Name == nameof(UserRoleType.SuperAdmin);

    public bool TwoFactorRequired => security.Value.AdminTwoFactorRequired;

    /// <summary>"Too many tries. Try again after 3:40 PM." in India time.</summary>
    public static string LockedMessage(DateTimeOffset until) =>
        $"Too many tries. Try again after {until.ToOffset(IndiaOffset).ToString("h:mm tt", CultureInfo.InvariantCulture)}.";

    public Task LogAsync(User? user, string action, int status, string? ip, CancellationToken ct, string? name = null) =>
        log.RecordAsync(new AdminActionEntry(user?.Id, name, AdminActionAreas.Service, "POST", "auth/login", action, null, status, ip), ct);

    /// <summary>A wrong password on a Super Admin: 3 in a row lock the account for 30 minutes.</summary>
    public async Task WrongPasswordAsync(User user, string? ip, CancellationToken ct)
    {
        user.FailedLoginAttempts++;
        if (user.FailedLoginAttempts >= MaxWrongPasswords)
        {
            user.LockoutEndDate = clock.UtcNow.Add(Lockout);
            user.FailedLoginAttempts = 0;
        }

        await dbContext.SaveChangesAsync(ct);
        await LogAsync(user, user.LockoutEndDate > clock.UtcNow ? "Sign-in failed: locked for 30 minutes" : "Sign-in failed: wrong password", 401, ip, ct);
    }

    /// <summary>The password was right: hands out the ticket for the second step, and nothing more.</summary>
    public async Task<AuthResponseDto> StartAsync(User user, CancellationToken ct)
    {
        user.FailedLoginAttempts = 0;
        var token = SecretHash.NewToken();
        var now = clock.UtcNow;
        var challenge = new TwoFactorChallenge
        {
            UserId = user.Id,
            TokenHash = SecretHash.Of(token),
            CreatedAt = now,
            ExpiresAt = now.Add(ChallengeLife),
        };

        var response = new AuthResponseDto { ChallengeToken = token };
        if (user.TwoFactorSecret is null)
        {
            var secret = Totp.NewSecret();
            var base32 = Base32.Encode(secret);
            challenge.Purpose = TwoFactorPurposes.Setup;
            challenge.PendingSecret = secrets.Protect(secret);
            response.RequiresTwoFactorSetup = true;
            response.TwoFactorSecret = string.Join(' ', Enumerable.Range(0, (base32.Length + 3) / 4)
                .Select(i => base32.Substring(i * 4, Math.Min(4, base32.Length - (i * 4)))));
            response.OtpauthUri = Totp.OtpauthUri(base32, user.Email ?? user.PhoneNumber ?? "Super Admin");
        }
        else
        {
            challenge.Purpose = TwoFactorPurposes.Login;
            response.RequiresTwoFactor = true;
        }

        dbContext.TwoFactorChallenges.Add(challenge);
        await dbContext.SaveChangesAsync(ct);
        return response;
    }

    /// <summary>Finds a live ticket of the purpose, with its account, or refuses with "expired".</summary>
    public async Task<(TwoFactorChallenge Challenge, User User)> TicketAsync(string token, string purpose, CancellationToken ct)
    {
        var hash = SecretHash.Of(token ?? string.Empty);
        var challenge = await dbContext.TwoFactorChallenges.FirstOrDefaultAsync(c => c.TokenHash == hash, ct);
        if (challenge is null || challenge.Purpose != purpose || challenge.UsedAt is not null
            || challenge.ExpiresAt <= clock.UtcNow || challenge.Attempts >= MaxWrongCodes)
        {
            throw new UnauthorizedAccessException(Expired);
        }

        var user = await dbContext.Users.Include(u => u.Role).FirstOrDefaultAsync(u => u.Id == challenge.UserId, ct);
        if (user is null || !user.IsActive || !IsSuperAdmin(user))
        {
            throw new UnauthorizedAccessException(Expired);
        }

        if (user.LockoutEndDate is { } until && until > clock.UtcNow)
        {
            throw new DomainException(LockedMessage(until));
        }

        return (challenge, user);
    }

    /// <summary>
    /// A wrong code: counted on the account (5 in a row lock it for 30 minutes) and on the ticket.
    /// Saved before the message goes back, so a burst of guesses gets no more tries.
    /// </summary>
    public async Task WrongCodeAsync(TwoFactorChallenge challenge, User user, string message, string? ip, CancellationToken ct)
    {
        challenge.Attempts++;
        user.FailedTwoFactorAttempts++;
        var locked = false;
        if (user.FailedTwoFactorAttempts >= MaxWrongCodes)
        {
            user.LockoutEndDate = clock.UtcNow.Add(Lockout);
            user.FailedTwoFactorAttempts = 0;
            challenge.UsedAt = clock.UtcNow;
            locked = true;
        }

        try
        {
            await dbContext.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new DomainException("Another try came in at the same time. Try again.");
        }

        await LogAsync(user, locked ? "Sign-in failed: wrong code, locked for 30 minutes" : "Sign-in failed: wrong code", 401, ip, ct);
        if (locked)
        {
            throw new DomainException(LockedMessage(user.LockoutEndDate!.Value));
        }

        throw new DomainException(message);
    }

    /// <summary>The code was right: the ticket is spent, the sign-in completes with real tokens.</summary>
    public async Task<AuthResponseDto> FinishAsync(TwoFactorChallenge challenge, User user, string? ip, string action, CancellationToken ct)
    {
        challenge.UsedAt = clock.UtcNow;
        user.FailedTwoFactorAttempts = 0;
        user.FailedLoginAttempts = 0;
        user.LockoutEndDate = null;
        user.LastLoginDate = clock.UtcNow;
        var (refreshToken, raw) = refreshTokens.Create(user.Id, ip);
        refreshTokenRepository.Add(refreshToken);
        try
        {
            await dbContext.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // The same ticket finished twice at once: only one may sign in.
            throw new UnauthorizedAccessException(Expired);
        }

        await LogAsync(user, action, 200, ip, ct);
        return new AuthResponseDto
        {
            AccessToken = jwt.GenerateAccessToken(user),
            RefreshToken = raw,
            AccessTokenExpiresAt = clock.UtcNow.AddMinutes(jwtSettings.Value.AccessTokenExpiryMinutes),
            User = user.ToDto(),
        };
    }

    /// <summary>Checks an authenticator code against the account's secret; the step is kept so it can't be used again.</summary>
    public bool CodeMatches(User user, string? code)
    {
        if (user.TwoFactorSecret is null || string.IsNullOrWhiteSpace(code))
        {
            return false;
        }

        var step = Totp.Match(secrets.Unprotect(user.TwoFactorSecret), code, clock.UtcNow, user.TwoFactorLastStep);
        if (step is null)
        {
            return false;
        }

        user.TwoFactorLastStep = step.Value;
        return true;
    }

    /// <summary>Uses up one backup code; false when it is wrong or already used.</summary>
    public async Task<bool> UseRecoveryCodeAsync(User user, string? typed, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(typed))
        {
            return false;
        }

        var hash = SecretHash.Of(SecretHash.NormalizeRecoveryCode(typed));
        var code = await dbContext.TwoFactorRecoveryCodes
            .FirstOrDefaultAsync(c => c.UserId == user.Id && c.CodeHash == hash && c.UsedAt == null, ct);
        if (code is null)
        {
            return false;
        }

        code.UsedAt = clock.UtcNow;
        return true;
    }

    /// <summary>Replaces every backup code with 10 new ones, returned once in plain text.</summary>
    public async Task<List<string>> NewRecoveryCodesAsync(User user, CancellationToken ct)
    {
        var old = await dbContext.TwoFactorRecoveryCodes.Where(c => c.UserId == user.Id).ToListAsync(ct);
        dbContext.TwoFactorRecoveryCodes.RemoveRange(old);
        var codes = Enumerable.Range(0, RecoveryCodeCount).Select(_ => SecretHash.NewRecoveryCode()).ToList();
        foreach (var code in codes)
        {
            dbContext.TwoFactorRecoveryCodes.Add(new TwoFactorRecoveryCode
            {
                UserId = user.Id,
                CodeHash = SecretHash.Of(code),
                CreatedAt = clock.UtcNow,
            });
        }

        return codes;
    }

    public byte[] PendingSecret(TwoFactorChallenge challenge) =>
        secrets.Unprotect(challenge.PendingSecret ?? throw new UnauthorizedAccessException(Expired));

    public void Enable(User user, byte[] secret, long step)
    {
        user.TwoFactorSecret = secrets.Protect(secret);
        user.TwoFactorEnabledAt = clock.UtcNow;
        user.TwoFactorLastStep = step;
    }

    public DateTimeOffset Now => clock.UtcNow;
}

// ---- Second step: a code (or a backup code) after the password -----------------------------------

public class TwoFactorLoginCommand : IRequest<AuthResponseDto>
{
    public string ChallengeToken { get; set; } = string.Empty;

    /// <summary>The 6-digit code from the authenticator app.</summary>
    public string? Code { get; set; }

    /// <summary>A backup code instead, when the phone is not at hand.</summary>
    public string? RecoveryCode { get; set; }

    public string? IpAddress { get; set; }
}

public class TwoFactorLoginCommandValidator : AbstractValidator<TwoFactorLoginCommand>
{
    public TwoFactorLoginCommandValidator()
    {
        RuleFor(x => x.ChallengeToken).NotEmpty().WithMessage(AdminSignIn.Expired);
        RuleFor(x => x).Must(x => !string.IsNullOrWhiteSpace(x.Code) || !string.IsNullOrWhiteSpace(x.RecoveryCode))
            .WithMessage("Enter the 6-digit code from your authenticator app.");
    }
}

public class TwoFactorLoginCommandHandler(AdminSignIn signIn) : IRequestHandler<TwoFactorLoginCommand, AuthResponseDto>
{
    public async Task<AuthResponseDto> Handle(TwoFactorLoginCommand request, CancellationToken cancellationToken)
    {
        var (challenge, user) = await signIn.TicketAsync(request.ChallengeToken, TwoFactorPurposes.Login, cancellationToken);

        if (!string.IsNullOrWhiteSpace(request.RecoveryCode))
        {
            if (!await signIn.UseRecoveryCodeAsync(user, request.RecoveryCode, cancellationToken))
            {
                await signIn.WrongCodeAsync(challenge, user, AdminSignIn.WrongRecoveryCode, request.IpAddress, cancellationToken);
            }

            return await signIn.FinishAsync(challenge, user, request.IpAddress, "Signed in with a backup code", cancellationToken);
        }

        if (!signIn.CodeMatches(user, request.Code))
        {
            await signIn.WrongCodeAsync(challenge, user, AdminSignIn.WrongCode, request.IpAddress, cancellationToken);
        }

        return await signIn.FinishAsync(challenge, user, request.IpAddress, "Signed in", cancellationToken);
    }
}

// ---- First time: link the authenticator app ----------------------------------------------------

public class TwoFactorSetupCommand : IRequest<AuthResponseDto>
{
    public string ChallengeToken { get; set; } = string.Empty;

    /// <summary>A code from the app after adding the secret, proving it was added right.</summary>
    public string Code { get; set; } = string.Empty;

    public string? IpAddress { get; set; }
}

public class TwoFactorSetupCommandValidator : AbstractValidator<TwoFactorSetupCommand>
{
    public TwoFactorSetupCommandValidator()
    {
        RuleFor(x => x.ChallengeToken).NotEmpty().WithMessage(AdminSignIn.Expired);
        RuleFor(x => x.Code).NotEmpty().WithMessage("Enter the 6-digit code the app shows for Zuno Admin.");
    }
}

public class TwoFactorSetupCommandHandler(AdminSignIn signIn) : IRequestHandler<TwoFactorSetupCommand, AuthResponseDto>
{
    public async Task<AuthResponseDto> Handle(TwoFactorSetupCommand request, CancellationToken cancellationToken)
    {
        var (challenge, user) = await signIn.TicketAsync(request.ChallengeToken, TwoFactorPurposes.Setup, cancellationToken);
        var secret = signIn.PendingSecret(challenge);
        var step = Totp.Match(secret, request.Code, signIn.Now, 0);
        if (step is null)
        {
            await signIn.WrongCodeAsync(challenge, user,
                "That code doesn't match. Check you added the key exactly, and that your phone's time is set automatically.",
                request.IpAddress, cancellationToken);
        }

        signIn.Enable(user, secret, step!.Value);
        var codes = await signIn.NewRecoveryCodesAsync(user, cancellationToken);
        var response = await signIn.FinishAsync(challenge, user, request.IpAddress, "Set up two-step sign-in and signed in", cancellationToken);
        response.RecoveryCodes = codes;
        return response;
    }
}

// ---- Signed in: the account's two-step status and new backup codes ---------------------------------

public class TwoFactorStatusDto
{
    public bool Required { get; set; }

    public bool Enabled { get; set; }

    public DateTimeOffset? EnabledAt { get; set; }

    public int RecoveryCodesLeft { get; set; }
}

public record GetTwoFactorStatusQuery : IRequest<TwoFactorStatusDto>;

public class NewRecoveryCodesCommand : IRequest<List<string>>
{
    /// <summary>A current authenticator code: new backup codes need the phone, not just a session.</summary>
    public string Code { get; set; } = string.Empty;
}

public class TwoFactorAccountHandlers(
    ICurrentUserService currentUser,
    IApplicationDbContext dbContext,
    AdminSignIn signIn,
    AdminActionLog log) :
    IRequestHandler<GetTwoFactorStatusQuery, TwoFactorStatusDto>,
    IRequestHandler<NewRecoveryCodesCommand, List<string>>
{
    public async Task<TwoFactorStatusDto> Handle(GetTwoFactorStatusQuery request, CancellationToken cancellationToken)
    {
        var user = await MeAsync(cancellationToken);
        return new TwoFactorStatusDto
        {
            Required = signIn.TwoFactorRequired,
            Enabled = user.TwoFactorSecret is not null,
            EnabledAt = user.TwoFactorEnabledAt,
            RecoveryCodesLeft = await dbContext.TwoFactorRecoveryCodes.CountAsync(c => c.UserId == user.Id && c.UsedAt == null, cancellationToken),
        };
    }

    public async Task<List<string>> Handle(NewRecoveryCodesCommand request, CancellationToken cancellationToken)
    {
        var user = await MeAsync(cancellationToken);
        if (user.TwoFactorSecret is null)
        {
            throw new DomainException("Two-step sign-in isn't set up on this account yet.");
        }

        if (!signIn.CodeMatches(user, request.Code))
        {
            throw new DomainException(AdminSignIn.WrongCode);
        }

        var codes = await signIn.NewRecoveryCodesAsync(user, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        await log.RecordAsync(new AdminActionEntry(user.Id, null, AdminActionAreas.Service, "POST", "auth/me/two-factor/recovery-codes",
            "Made new backup codes", null, 200, null), cancellationToken);
        return codes;
    }

    private async Task<User> MeAsync(CancellationToken cancellationToken)
    {
        var id = currentUser.UserId ?? throw new UnauthorizedAccessException("User is not authenticated.");
        return await dbContext.Users.Include(u => u.Role).FirstOrDefaultAsync(u => u.Id == id, cancellationToken)
            ?? throw new EntityNotFoundException("User", id);
    }
}
