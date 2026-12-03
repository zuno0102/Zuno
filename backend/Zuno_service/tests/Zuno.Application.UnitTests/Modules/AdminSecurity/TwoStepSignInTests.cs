using FluentAssertions;
using Moq;
using Zuno.Application.Common.Interfaces;
using Zuno.Application.Common.Security;
using Zuno.Application.Modules.AdminSecurity;
using Zuno.Application.Modules.Authentication.DTOs;
using Zuno.Domain.Entities;
using Zuno.Domain.Exceptions;

namespace Zuno.Application.UnitTests.Modules.AdminSecurity;

/// <summary>
/// The second step of a Super Admin's sign-in, from the ticket the password gave: first-time setup,
/// a code, a backup code, and every way it is refused.
/// </summary>
public class TwoStepSignInTests
{
    private const string Secret = "JBSWY3DPEHPK3PXPJBSWY3DPEHPK3PXP";

    private readonly AdminSignInFixture _f = new();

    private Task<string> TicketFor(User user) =>
        _f.SignIn.StartAsync(user, CancellationToken.None).ContinueWith(t => t.Result.ChallengeToken!);

    private Task<AuthResponseDto> Code(string ticket, string? code = null, string? backup = null) =>
        new TwoFactorLoginCommandHandler(_f.SignIn).Handle(
            new TwoFactorLoginCommand { ChallengeToken = ticket, Code = code, RecoveryCode = backup, IpAddress = "10.0.0.9" },
            CancellationToken.None);

    [Fact]
    public async Task Setup_with_the_code_from_the_given_secret_turns_it_on_and_signs_in()
    {
        var user = _f.SuperAdmin();
        var start = await _f.SignIn.StartAsync(user, CancellationToken.None);
        var secret = start.TwoFactorSecret!;

        var result = await new TwoFactorSetupCommandHandler(_f.SignIn).Handle(
            new TwoFactorSetupCommand { ChallengeToken = start.ChallengeToken!, Code = _f.CodeFor(secret) },
            CancellationToken.None);

        result.AccessToken.Should().Be("access-token");
        result.RefreshToken.Should().Be("raw-refresh-token");
        result.RecoveryCodes.Should().HaveCount(10).And.OnlyHaveUniqueItems();
        user.TwoFactorSecret.Should().NotBeNull();
        _f.Secrets.Unprotect(user.TwoFactorSecret!).Should().Equal(Base32.Decode(secret));
        user.TwoFactorEnabledAt.Should().Be(_f.Now);
        _f.RecoveryCodes.Should().HaveCount(10).And.OnlyContain(c => c.UserId == user.Id && c.UsedAt == null);
        _f.RecoveryCodes.Select(c => c.CodeHash).Should().NotIntersectWith(result.RecoveryCodes!, "only hashes are kept");
        _f.Challenges.Single().UsedAt.Should().Be(_f.Now);
        _f.Actions.Should().ContainSingle(a => a.Action == "Set up two-step sign-in and signed in" && a.StatusCode == 200);
        _f.RefreshTokens.Verify(r => r.Add(It.IsAny<RefreshToken>()), Times.Once);
    }

    [Fact]
    public async Task Setup_with_a_wrong_code_changes_nothing()
    {
        var user = _f.SuperAdmin();
        var start = await _f.SignIn.StartAsync(user, CancellationToken.None);

        await FluentActions.Awaiting(() => new TwoFactorSetupCommandHandler(_f.SignIn).Handle(
                new TwoFactorSetupCommand { ChallengeToken = start.ChallengeToken!, Code = "000000" }, CancellationToken.None))
            .Should().ThrowAsync<DomainException>().WithMessage("That code doesn't match*");

        user.TwoFactorSecret.Should().BeNull();
        _f.RecoveryCodes.Should().BeEmpty();
        _f.Challenges.Single().Attempts.Should().Be(1);
    }

    [Fact]
    public async Task A_code_signs_in_and_the_ticket_cannot_be_used_again()
    {
        var user = _f.SuperAdmin(Secret);
        var ticket = await TicketFor(user);

        var result = await Code(ticket, _f.CodeFor(Secret));

        result.AccessToken.Should().Be("access-token");
        user.LastLoginDate.Should().Be(_f.Now);
        _f.Actions.Should().ContainSingle(a => a.Action == "Signed in" && a.Ip == "10.0.0.9");

        await FluentActions.Awaiting(() => Code(ticket, _f.CodeFor(Secret, 1)))
            .Should().ThrowAsync<UnauthorizedAccessException>().WithMessage(AdminSignIn.Expired);
    }

    [Fact]
    public async Task The_same_code_cannot_sign_in_twice()
    {
        var user = _f.SuperAdmin(Secret);
        var code = _f.CodeFor(Secret);
        await Code(await TicketFor(user), code);

        await FluentActions.Awaiting(async () => await Code(await TicketFor(user), code))
            .Should().ThrowAsync<DomainException>().WithMessage(AdminSignIn.WrongCode);
    }

    [Fact]
    public async Task A_wrong_code_is_refused_and_counted()
    {
        var user = _f.SuperAdmin(Secret);
        var ticket = await TicketFor(user);

        await FluentActions.Awaiting(() => Code(ticket, "000000"))
            .Should().ThrowAsync<DomainException>().WithMessage(AdminSignIn.WrongCode);

        user.FailedTwoFactorAttempts.Should().Be(1);
        _f.Challenges.Single().Attempts.Should().Be(1);
        _f.Actions.Should().ContainSingle(a => a.Action == "Sign-in failed: wrong code" && a.StatusCode == 401);

        // The right code still works on the same ticket after one slip.
        (await Code(ticket, _f.CodeFor(Secret))).AccessToken.Should().Be("access-token");
        user.FailedTwoFactorAttempts.Should().Be(0);
    }

    [Fact]
    public async Task Five_wrong_codes_lock_the_account_for_30_minutes()
    {
        var user = _f.SuperAdmin(Secret);
        var ticket = await TicketFor(user);
        for (var i = 0; i < 4; i++)
        {
            await FluentActions.Awaiting(() => Code(ticket, "000000")).Should().ThrowAsync<DomainException>().WithMessage(AdminSignIn.WrongCode);
        }

        await FluentActions.Awaiting(() => Code(ticket, "000000"))
            .Should().ThrowAsync<DomainException>().WithMessage("Too many tries. Try again after 4:00 PM.");

        user.LockoutEndDate.Should().Be(_f.Now.AddMinutes(30));
        _f.Actions.Last().Action.Should().Be("Sign-in failed: wrong code, locked for 30 minutes");

        // Even the right code on a new ticket waits for the lock.
        var next = new TwoFactorChallenge
        {
            UserId = user.Id, TokenHash = SecretHash.Of("t2"), Purpose = TwoFactorPurposes.Login,
            CreatedAt = _f.Now, ExpiresAt = _f.Now.AddMinutes(5),
        };
        _f.Challenges.Add(next);
        await FluentActions.Awaiting(() => Code("t2", _f.CodeFor(Secret)))
            .Should().ThrowAsync<DomainException>().WithMessage("Too many tries*");
    }

    [Fact]
    public async Task A_backup_code_signs_in_once()
    {
        var user = _f.SuperAdmin(Secret);
        var codes = await _f.SignIn.NewRecoveryCodesAsync(user, CancellationToken.None);

        var result = await Code(await TicketFor(user), backup: codes[3].ToUpperInvariant());

        result.AccessToken.Should().Be("access-token");
        _f.RecoveryCodes.Count(c => c.UsedAt != null).Should().Be(1);
        _f.Actions.Should().ContainSingle(a => a.Action == "Signed in with a backup code");

        await FluentActions.Awaiting(async () => await Code(await TicketFor(user), backup: codes[3]))
            .Should().ThrowAsync<DomainException>().WithMessage(AdminSignIn.WrongRecoveryCode);
    }

    [Fact]
    public async Task An_expired_or_unknown_ticket_or_one_for_setup_is_refused()
    {
        var user = _f.SuperAdmin(Secret);
        var ticket = await TicketFor(user);

        await FluentActions.Awaiting(() => Code("not-a-ticket", _f.CodeFor(Secret)))
            .Should().ThrowAsync<UnauthorizedAccessException>().WithMessage(AdminSignIn.Expired);
        await FluentActions.Awaiting(() => new TwoFactorSetupCommandHandler(_f.SignIn).Handle(
                new TwoFactorSetupCommand { ChallengeToken = ticket, Code = _f.CodeFor(Secret) }, CancellationToken.None))
            .Should().ThrowAsync<UnauthorizedAccessException>("a sign-in ticket cannot set up a new app");

        _f.Now = _f.Now.AddMinutes(5);
        await FluentActions.Awaiting(() => Code(ticket, _f.CodeFor(Secret)))
            .Should().ThrowAsync<UnauthorizedAccessException>().WithMessage(AdminSignIn.Expired);
    }

    [Fact]
    public async Task A_ticket_stops_working_if_the_account_is_no_longer_a_Super_Admin()
    {
        var user = _f.SuperAdmin(Secret);
        var ticket = await TicketFor(user);
        user.Role = new Role { Name = "Customer" };

        await FluentActions.Awaiting(() => Code(ticket, _f.CodeFor(Secret)))
            .Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [Fact]
    public async Task New_backup_codes_need_a_current_code_and_replace_the_old_ones()
    {
        var user = _f.SuperAdmin(Secret);
        var old = await _f.SignIn.NewRecoveryCodesAsync(user, CancellationToken.None);
        var me = new Mock<ICurrentUserService>();
        me.Setup(m => m.UserId).Returns(user.Id);
        var handlers = new TwoFactorAccountHandlers(me.Object, _f.Db.Object, _f.SignIn, _f.Log);

        await FluentActions.Awaiting(() => handlers.Handle(new NewRecoveryCodesCommand { Code = "000000" }, CancellationToken.None))
            .Should().ThrowAsync<DomainException>().WithMessage(AdminSignIn.WrongCode);

        var fresh = await handlers.Handle(new NewRecoveryCodesCommand { Code = _f.CodeFor(Secret) }, CancellationToken.None);

        fresh.Should().HaveCount(10).And.NotIntersectWith(old);
        _f.RecoveryCodes.Should().HaveCount(10);
        _f.RecoveryCodes.Select(c => c.CodeHash).Should().BeEquivalentTo(fresh.Select(SecretHash.Of));
        _f.Actions.Should().ContainSingle(a => a.Action == "Made new backup codes");

        var status = await handlers.Handle(new GetTwoFactorStatusQuery(), CancellationToken.None);
        status.Enabled.Should().BeTrue();
        status.Required.Should().BeTrue();
        status.RecoveryCodesLeft.Should().Be(10);
    }
}
