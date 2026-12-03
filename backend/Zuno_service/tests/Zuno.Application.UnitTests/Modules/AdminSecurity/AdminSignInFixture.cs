using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Zuno.Application.Common.Interfaces;
using Zuno.Application.Common.Security;
using Zuno.Application.Common.Settings;
using Zuno.Application.Modules.AdminSecurity;
using Zuno.Application.Modules.Authentication.Common;
using Zuno.Domain.Entities;

namespace Zuno.Application.UnitTests.Modules.AdminSecurity;

/// <summary>
/// A real <see cref="AdminSignIn"/> over lists in memory: what it saves can be read from the lists,
/// and the clock can be moved.
/// </summary>
public sealed class AdminSignInFixture
{
    public DateTimeOffset Now { get; set; } = new(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);

    public Mock<IApplicationDbContext> Db { get; } = new();
    public Mock<IDateTimeProvider> Clock { get; } = new();
    public Mock<IJwtTokenService> Jwt { get; } = new();
    public Mock<IRefreshTokenRepository> RefreshTokens { get; } = new();
    public SecuritySettings Security { get; } = new();

    public List<User> Users { get; } = [];
    public List<TwoFactorChallenge> Challenges { get; } = [];
    public List<TwoFactorRecoveryCode> RecoveryCodes { get; } = [];
    public List<AdminAction> Actions { get; } = [];

    public IOptions<JwtSettings> JwtSettings { get; } = Options.Create(new JwtSettings
    {
        Issuer = "test",
        Audience = "test",
        SigningKey = new string('a', 32),
        AccessTokenExpiryMinutes = 15,
        RefreshTokenExpiryDays = 14,
    });

    public AdminSignInFixture()
    {
        Clock.Setup(c => c.UtcNow).Returns(() => Now);
        Db.Setup(d => d.Users).Returns(() => TestDbSet.Over(Users));
        Db.Setup(d => d.TwoFactorChallenges).Returns(() => TestDbSet.Over(Challenges));
        Db.Setup(d => d.TwoFactorRecoveryCodes).Returns(() => TestDbSet.Over(RecoveryCodes));
        Db.Setup(d => d.AdminActions).Returns(() => TestDbSet.Over(Actions));
        Jwt.Setup(j => j.GenerateAccessToken(It.IsAny<User>())).Returns("access-token");
        Jwt.Setup(j => j.GenerateRefreshToken()).Returns("raw-refresh-token");
        Jwt.Setup(j => j.HashToken(It.IsAny<string>())).Returns("hashed-refresh-token");
    }

    public TwoFactorSecrets Secrets => new(Options.Create(Security), JwtSettings);

    public RefreshTokenFactory RefreshTokenFactory => new(Jwt.Object, Clock.Object, JwtSettings);

    public AdminActionLog Log => new(Db.Object, Clock.Object, NullLogger<AdminActionLog>.Instance);

    public AdminSignIn SignIn => new(
        Db.Object, Clock.Object, Options.Create(Security), Secrets, Jwt.Object, JwtSettings,
        RefreshTokenFactory, RefreshTokens.Object, Log);

    public User SuperAdmin(string? secretBase32 = null)
    {
        var user = new User
        {
            Email = "admin@zuno.test",
            PasswordHash = "hashed-password",
            FirstName = "Asha",
            LastName = "Admin",
            IsActive = true,
            Role = new Role { Name = "SuperAdmin" },
        };
        if (secretBase32 is not null)
        {
            user.TwoFactorSecret = Secrets.Protect(Base32.Decode(secretBase32));
            user.TwoFactorEnabledAt = Now;
        }

        Users.Add(user);
        return user;
    }

    /// <summary>What the phone would show now for a secret the server handed out.</summary>
    public string CodeFor(string secretBase32, int stepsAhead = 0) =>
        Totp.Code(Base32.Decode(secretBase32), Totp.StepAt(Now) + stepsAhead);
}
