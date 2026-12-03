namespace Zuno.Application.Modules.Authentication.DTOs;

/// <summary>
/// A sign-in's answer. Usually the tokens and the user. For a Super Admin it is first the second
/// step instead: <see cref="RequiresTwoFactor"/> (enter the app's code) or
/// <see cref="RequiresTwoFactorSetup"/> (link an authenticator app), with a
/// <see cref="ChallengeToken"/> and no tokens or user at all.
/// </summary>
public class AuthResponseDto
{
    public string AccessToken { get; set; } = string.Empty;

    public string RefreshToken { get; set; } = string.Empty;

    public DateTimeOffset AccessTokenExpiresAt { get; set; }

    public UserDto User { get; set; } = null!;

    /// <summary>The password was right; a code from the authenticator app is needed next.</summary>
    public bool RequiresTwoFactor { get; set; }

    /// <summary>The password was right; the authenticator app must be linked first.</summary>
    public bool RequiresTwoFactorSetup { get; set; }

    /// <summary>The single-use ticket for the second step; it lasts a few minutes.</summary>
    public string? ChallengeToken { get; set; }

    /// <summary>The new secret to type into the authenticator app (setup only), in groups of four.</summary>
    public string? TwoFactorSecret { get; set; }

    /// <summary>The same secret as an <c>otpauth://</c> address, for a QR code or a tap (setup only).</summary>
    public string? OtpauthUri { get; set; }

    /// <summary>The 10 backup codes, shown once: right after setup or when made again.</summary>
    public List<string>? RecoveryCodes { get; set; }
}
