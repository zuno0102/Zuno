using FluentAssertions;
using Microsoft.Extensions.Options;
using Moq;
using Zuno.Application.Common.Interfaces;
using Zuno.Application.Common.Settings;
using Zuno.Application.Modules.AdminSecurity;
using Zuno.Application.Modules.Authentication.Commands.Login;
using Zuno.Application.Modules.Authentication.Common;
using Zuno.Application.Modules.Authentication.DTOs;
using Zuno.Application.Modules.Business.Common;
using Zuno.Application.UnitTests.Modules.AdminSecurity;
using Zuno.Domain.Entities;
using Zuno.Domain.Exceptions;

namespace Zuno.Application.UnitTests.Modules.Authentication.Commands.Login;

public class LoginCommandHandlerTests
{
    private readonly Mock<IUserRepository> _userRepositoryMock = new();
    private readonly Mock<IRefreshTokenRepository> _refreshTokenRepositoryMock = new();
    private readonly Mock<IApplicationDbContext> _dbContextMock = new();
    private readonly Mock<IPasswordHasher> _passwordHasherMock = new();
    private readonly Mock<IJwtTokenService> _jwtTokenServiceMock = new();
    private readonly Mock<IDateTimeProvider> _dateTimeProviderMock = new();
    private readonly DateTimeOffset _now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>The Super Admin's stricter sign-in, real, over lists in memory.</summary>
    private readonly AdminSignInFixture _admin;

    private readonly LoginCommandHandler _sut;

    public LoginCommandHandlerTests()
    {
        _dateTimeProviderMock.Setup(p => p.UtcNow).Returns(_now);
        _admin = new AdminSignInFixture { Now = _now };

        var jwtSettings = Options.Create(new JwtSettings
        {
            Issuer = "test",
            Audience = "test",
            SigningKey = new string('a', 32),
            AccessTokenExpiryMinutes = 15,
            RefreshTokenExpiryDays = 14,
        });

        var refreshTokenFactory = new RefreshTokenFactory(_jwtTokenServiceMock.Object, _dateTimeProviderMock.Object, jwtSettings);

        _sut = new LoginCommandHandler(
            _userRepositoryMock.Object,
            _refreshTokenRepositoryMock.Object,
            _dbContextMock.Object,
            _passwordHasherMock.Object,
            _jwtTokenServiceMock.Object,
            _dateTimeProviderMock.Object,
            jwtSettings,
            new BusinessApproval(
                new BusinessVerificationCheck(), Options.Create(new VerificationSettings()), _dateTimeProviderMock.Object),
            refreshTokenFactory,
            _admin.SignIn);
    }

    private User SuperAdminWithPassword(string password, string? secret = null, short failedAttempts = 0, DateTimeOffset? lockoutEndDate = null)
    {
        var user = _admin.SuperAdmin(secret);
        user.FailedLoginAttempts = failedAttempts;
        user.LockoutEndDate = lockoutEndDate;
        _userRepositoryMock
            .Setup(r => r.GetByEmailOrPhoneAsync("admin@zuno.test", It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);
        _passwordHasherMock.Setup(h => h.Verify(It.IsAny<string>(), user.PasswordHash)).Returns<string, string>((typed, _) => typed == password);
        return user;
    }

    private Task<AuthResponseDto> SignIn(string password) => _sut.Handle(
        new LoginCommand { EmailOrPhone = "admin@zuno.test", Password = password, IpAddress = "10.0.0.9" },
        CancellationToken.None);

    [Fact]
    public async Task Super_Admin_right_password_first_time_gets_a_setup_ticket_and_no_tokens()
    {
        SuperAdminWithPassword("right");

        var result = await SignIn("right");

        result.RequiresTwoFactorSetup.Should().BeTrue();
        result.RequiresTwoFactor.Should().BeFalse();
        result.AccessToken.Should().BeNullOrEmpty();
        result.RefreshToken.Should().BeNullOrEmpty();
        result.ChallengeToken.Should().NotBeNullOrEmpty();
        result.TwoFactorSecret.Should().MatchRegex("^([A-Z2-7]{4} ){7}[A-Z2-7]{4}$", "32 letters, read out in groups of 4");
        result.OtpauthUri.Should().StartWith("otpauth://totp/").And.Contain(result.TwoFactorSecret!.Replace(" ", string.Empty));
        var challenge = _admin.Challenges.Should().ContainSingle().Subject;
        challenge.Purpose.Should().Be(TwoFactorPurposes.Setup);
        challenge.TokenHash.Should().NotBe(result.ChallengeToken, "only a hash of the ticket is kept");
        challenge.ExpiresAt.Should().Be(_now.AddMinutes(5));
        challenge.PendingSecret.Should().NotContain(result.TwoFactorSecret.Replace(" ", string.Empty));
        _refreshTokenRepositoryMock.Verify(r => r.Add(It.IsAny<RefreshToken>()), Times.Never);
    }

    [Fact]
    public async Task Super_Admin_with_an_app_gets_a_code_ticket_and_no_tokens()
    {
        SuperAdminWithPassword("right", secret: "JBSWY3DPEHPK3PXPJBSWY3DPEHPK3PXP");

        var result = await SignIn("right");

        result.RequiresTwoFactor.Should().BeTrue();
        result.RequiresTwoFactorSetup.Should().BeFalse();
        result.AccessToken.Should().BeNullOrEmpty();
        result.TwoFactorSecret.Should().BeNull("the secret is shown only at setup");
        _admin.Challenges.Single().Purpose.Should().Be(TwoFactorPurposes.Login);
        _refreshTokenRepositoryMock.Verify(r => r.Add(It.IsAny<RefreshToken>()), Times.Never);
    }

    [Fact]
    public async Task Super_Admin_signs_in_with_the_password_alone_when_the_emergency_switch_is_off()
    {
        _admin.Security.AdminTwoFactorRequired = false;
        var user = SuperAdminWithPassword("right");
        _jwtTokenServiceMock.Setup(j => j.GenerateAccessToken(user)).Returns("access-token");
        _jwtTokenServiceMock.Setup(j => j.GenerateRefreshToken()).Returns("raw-refresh-token");
        _jwtTokenServiceMock.Setup(j => j.HashToken("raw-refresh-token")).Returns("hashed-refresh-token");

        var result = await SignIn("right");

        result.AccessToken.Should().Be("access-token");
        result.RequiresTwoFactor.Should().BeFalse();
        _admin.Challenges.Should().BeEmpty();
        _admin.Actions.Should().ContainSingle(a => a.Action == "Signed in (two-step sign-in is switched off)");
    }

    [Fact]
    public async Task Super_Admin_is_locked_for_30_minutes_after_the_third_wrong_password()
    {
        var user = SuperAdminWithPassword("right");

        await FluentActions.Awaiting(() => SignIn("wrong")).Should().ThrowAsync<UnauthorizedAccessException>();
        await FluentActions.Awaiting(() => SignIn("wrong")).Should().ThrowAsync<UnauthorizedAccessException>();
        user.LockoutEndDate.Should().BeNull("two wrong passwords are not yet a lock");
        user.FailedLoginAttempts.Should().Be(2);

        await FluentActions.Awaiting(() => SignIn("wrong")).Should().ThrowAsync<UnauthorizedAccessException>();

        user.LockoutEndDate.Should().Be(_now.AddMinutes(30));
        _admin.Actions.Select(a => a.Action).Should().Equal(
            "Sign-in failed: wrong password", "Sign-in failed: wrong password", "Sign-in failed: locked for 30 minutes");
        _admin.Actions.Should().AllSatisfy(a => a.Ip.Should().Be("10.0.0.9"));
    }

    [Fact]
    public async Task Others_still_get_five_wrong_passwords_and_15_minutes()
    {
        var user = CreateUser(failedAttempts: 2);
        _userRepositoryMock
            .Setup(r => r.GetByEmailOrPhoneAsync("customer@example.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);
        _passwordHasherMock.Setup(h => h.Verify("wrong-password", user.PasswordHash)).Returns(false);

        await FluentActions.Awaiting(() => _sut.Handle(
            new LoginCommand { EmailOrPhone = "customer@example.com", Password = "wrong-password" },
            CancellationToken.None)).Should().ThrowAsync<UnauthorizedAccessException>();

        user.FailedLoginAttempts.Should().Be(3);
        user.LockoutEndDate.Should().BeNull("a third wrong password locks only a Super Admin");
        _admin.Actions.Should().BeEmpty("only Super Admin sign-ins are in the admin log");
    }

    [Fact]
    public async Task A_locked_Super_Admin_is_told_when_to_come_back_in_India_time()
    {
        var until = DateTimeOffset.UtcNow.AddMinutes(10);
        SuperAdminWithPassword("right", lockoutEndDate: until);

        var act = () => SignIn("right");

        await act.Should().ThrowAsync<DomainException>().WithMessage(AdminSignIn.LockedMessage(until));
        (await act.Should().ThrowAsync<DomainException>()).Which.Message.Should().StartWith("Too many tries. Try again after ");
        _admin.Challenges.Should().BeEmpty("a right password does not get past a lock");
    }

    private static User CreateUser(bool isActive = true, short failedAttempts = 0, DateTimeOffset? lockoutEndDate = null) => new()
    {
        Id = Guid.NewGuid(),
        Email = "customer@example.com",
        PasswordHash = "hashed-password",
        FirstName = "Asha",
        LastName = "Rao",
        IsActive = isActive,
        FailedLoginAttempts = failedAttempts,
        LockoutEndDate = lockoutEndDate,
        Role = new Role { Id = Guid.NewGuid(), Name = "Customer" },
    };

    [Fact]
    public async Task Should_Return_AuthResponse_On_Successful_Login()
    {
        var user = CreateUser();
        _userRepositoryMock
            .Setup(r => r.GetByEmailOrPhoneAsync("customer@example.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);
        _passwordHasherMock.Setup(h => h.Verify("correct-password", user.PasswordHash)).Returns(true);
        _jwtTokenServiceMock.Setup(j => j.GenerateAccessToken(user)).Returns("access-token");
        _jwtTokenServiceMock.Setup(j => j.GenerateRefreshToken()).Returns("raw-refresh-token");
        _jwtTokenServiceMock.Setup(j => j.HashToken("raw-refresh-token")).Returns("hashed-refresh-token");

        var result = await _sut.Handle(
            new LoginCommand { EmailOrPhone = "customer@example.com", Password = "correct-password" },
            CancellationToken.None);

        result.AccessToken.Should().Be("access-token");
        result.RefreshToken.Should().Be("raw-refresh-token");
        user.FailedLoginAttempts.Should().Be(0);
        user.LastLoginDate.Should().Be(_now);
        _refreshTokenRepositoryMock.Verify(r => r.Add(It.IsAny<RefreshToken>()), Times.Once);
        _dbContextMock.Verify(d => d.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Should_Throw_When_User_Not_Found()
    {
        _userRepositoryMock
            .Setup(r => r.GetByEmailOrPhoneAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);

        var act = () => _sut.Handle(
            new LoginCommand { EmailOrPhone = "unknown@example.com", Password = "whatever" },
            CancellationToken.None);

        await act.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [Fact]
    public async Task Should_Throw_And_Increment_FailedAttempts_On_Wrong_Password()
    {
        var user = CreateUser(failedAttempts: 2);
        _userRepositoryMock
            .Setup(r => r.GetByEmailOrPhoneAsync("customer@example.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);
        _passwordHasherMock.Setup(h => h.Verify("wrong-password", user.PasswordHash)).Returns(false);

        var act = () => _sut.Handle(
            new LoginCommand { EmailOrPhone = "customer@example.com", Password = "wrong-password" },
            CancellationToken.None);

        await act.Should().ThrowAsync<UnauthorizedAccessException>();
        user.FailedLoginAttempts.Should().Be(3);
        user.LockoutEndDate.Should().BeNull();
    }

    [Fact]
    public async Task Should_Lock_Account_After_Fifth_Failed_Attempt()
    {
        var user = CreateUser(failedAttempts: 4);
        _userRepositoryMock
            .Setup(r => r.GetByEmailOrPhoneAsync("customer@example.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);
        _passwordHasherMock.Setup(h => h.Verify("wrong-password", user.PasswordHash)).Returns(false);

        var act = () => _sut.Handle(
            new LoginCommand { EmailOrPhone = "customer@example.com", Password = "wrong-password" },
            CancellationToken.None);

        await act.Should().ThrowAsync<UnauthorizedAccessException>();
        user.FailedLoginAttempts.Should().Be(5);
        user.LockoutEndDate.Should().Be(_now.AddMinutes(15));
    }

    [Fact]
    public async Task Should_Throw_When_Account_Is_Locked_Out()
    {
        // User.IsLockedOut compares against the real system clock, not IDateTimeProvider,
        // so the lockout must be set relative to actual UtcNow to simulate an active lockout.
        var user = CreateUser(lockoutEndDate: DateTimeOffset.UtcNow.AddMinutes(10));
        _userRepositoryMock
            .Setup(r => r.GetByEmailOrPhoneAsync("customer@example.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        var act = () => _sut.Handle(
            new LoginCommand { EmailOrPhone = "customer@example.com", Password = "whatever" },
            CancellationToken.None);

        await act.Should().ThrowAsync<UnauthorizedAccessException>();
        _passwordHasherMock.Verify(h => h.Verify(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Should_Throw_When_User_Is_Inactive()
    {
        var user = CreateUser(isActive: false);
        _userRepositoryMock
            .Setup(r => r.GetByEmailOrPhoneAsync("customer@example.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        var act = () => _sut.Handle(
            new LoginCommand { EmailOrPhone = "customer@example.com", Password = "whatever" },
            CancellationToken.None);

        await act.Should().ThrowAsync<UnauthorizedAccessException>();
    }
}
