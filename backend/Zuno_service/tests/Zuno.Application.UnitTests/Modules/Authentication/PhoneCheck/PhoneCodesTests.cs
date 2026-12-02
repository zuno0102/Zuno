using FluentAssertions;
using Microsoft.Extensions.Options;
using Moq;
using Zuno.Application.Common.Interfaces;
using Zuno.Application.Common.Settings;
using Zuno.Application.Modules.Authentication.Commands.Register;
using Zuno.Application.Modules.Authentication.PhoneCheck;
using Zuno.Domain.Entities;
using Zuno.Domain.Exceptions;

namespace Zuno.Application.UnitTests.Modules.Authentication.PhoneCheck;

/// <summary>
/// The SMS code that proves a mobile is the person's own: sending, the limits, checking, and the
/// words the person reads for every refusal, at sign-up and for a signed-in account.
/// </summary>
public class PhoneCodesTests
{
    private const string Phone = "9847043210";

    private readonly List<PhoneVerification> _rows = [];
    private readonly List<User> _users = [];
    private readonly Mock<IApplicationDbContext> _db = new();
    private readonly Mock<IDateTimeProvider> _clock = new();
    private readonly Mock<ICurrentUserService> _currentUser = new();
    private readonly FakeSender _sender = new();
    private readonly PhoneOtpSettings _settings = new() { Mode = PhoneOtpModes.Test };
    private DateTimeOffset _now = new(2026, 12, 1, 5, 0, 0, TimeSpan.Zero); // 10:30 AM in India

    private readonly User _me = new()
    {
        Id = Guid.NewGuid(),
        PhoneNumber = "9037011872",
        FirstName = "Rahul",
        LastName = "Menon",
        Role = new Role { Name = "Customer" },
    };

    public PhoneCodesTests()
    {
        _users.Add(_me);
        _db.Setup(d => d.PhoneVerifications).Returns(() => TestDbSet.Over(_rows));
        _db.Setup(d => d.Users).Returns(() => TestDbSet.Over(_users));
        _clock.Setup(c => c.UtcNow).Returns(() => _now);
        _currentUser.Setup(c => c.UserId).Returns(_me.Id);
    }

    private readonly Mock<IFirebasePhoneProof> _firebase = new();

    private PhoneCodes Codes() => new(_db.Object, _sender, Options.Create(_settings), _clock.Object, _firebase.Object);

    private MyPhoneHandlers Mine() => new(_currentUser.Object, _db.Object, _clock.Object, Codes());

    private Task<PhoneCodeSentDto> SendSignUp() =>
        Codes().SendAsync(PhoneVerificationFields.SignUpOwner, Phone, CancellationToken.None);

    private Task Check(string? code) =>
        Codes().CheckAsync(PhoneVerificationFields.SignUpOwner, Phone, code, null, CancellationToken.None);

    private static async Task<string> Says(Func<Task> act) =>
        (await act.Should().ThrowAsync<DomainException>()).Which.Message;

    [Fact]
    public async Task Send_SendsASixDigitCode()
    {
        var sent = await SendSignUp();

        _sender.Sent.Should().ContainSingle().Which.Phone.Should().Be(Phone);
        _sender.LastCode.Should().MatchRegex(@"^\d{6}$");
        sent.Required.Should().BeTrue();
        sent.ExpiresInSeconds.Should().Be(300);
        sent.ResendInSeconds.Should().Be(30);
        sent.TestCode.Should().Be(_sender.LastCode, "the test sender shows the code");
        _rows.Single().CodeHash.Should().NotContain(_sender.LastCode!, "only a hash of the code is kept");
    }

    [Fact]
    public async Task Send_ARealSenderNeverReturnsTheCode()
    {
        _sender.Shows = false;

        var sent = await SendSignUp();

        sent.TestCode.Should().BeNull();
    }

    [Fact]
    public async Task Send_AgainWithin30Seconds_SaysHowLongToWait()
    {
        await SendSignUp();
        _now = _now.AddSeconds(18);

        (await Says(SendSignUp)).Should().Be("Wait 12 seconds before asking for a new code.");
    }

    [Fact]
    public async Task Send_TheEleventhCodeToANumberInAnHour_IsRefused()
    {
        for (var i = 0; i < 10; i++)
        {
            _rows.Add(new PhoneVerification { OwnerKey = Guid.NewGuid().ToString("N"), Phone = Phone, SendWindowStartedAt = _now.AddMinutes(-5), SendsInWindow = 1 });
        }

        (await Says(SendSignUp)).Should().Be("Too many codes were sent to this number. Try again in an hour.");
        _sender.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task Check_TheRightCode_UsesItUp()
    {
        await SendSignUp();

        await Check(_sender.LastCode);

        _rows.Single().CodeHash.Should().BeNull();
        (await Says(() => Check(_sender.LastCode))).Should().Be("Tap Resend to get a code.");
    }

    [Fact]
    public async Task Check_AWrongCode_SaysHowManyTriesAreLeft()
    {
        await SendSignUp();

        (await Says(() => Check(Wrong()))).Should().Be("That code is wrong. 2 tries left.");
        (await Says(() => Check(Wrong()))).Should().Be("That code is wrong. 1 try left.");
        (await Says(() => Check(Wrong()))).Should().Be("That code is wrong. Tap Resend for a new code.");
        (await Says(() => Check(_sender.LastCode))).Should().Be("3 wrong codes. Tap Resend for a new code.");
    }

    [Fact]
    public async Task Check_AfterFiveMinutes_SaysTheCodeHasExpired()
    {
        await SendSignUp();
        _now = _now.AddMinutes(6);

        (await Says(() => Check(_sender.LastCode))).Should().Be("That code has expired. Tap Resend for a new one.");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Check_NoCode_AsksForIt(string? code)
    {
        await SendSignUp();

        (await Says(() => Check(code))).Should().Be(PhoneCodes.CodeMissing);
    }

    [Fact]
    public async Task Check_ACodeSentForAnotherOwner_IsNotAccepted()
    {
        await Codes().SendAsync(PhoneVerificationFields.AccountOwner(_me.Id), Phone, CancellationToken.None);

        (await Says(() => Check(_sender.LastCode))).Should().Be("Tap Resend to get a code.");
    }

    [Fact]
    public async Task Check_ACodeTypedWithSpaces_IsAccepted()
    {
        await SendSignUp();

        await Check($" {_sender.LastCode} ");

        _rows.Single().CodeHash.Should().BeNull();
    }

    // ---- Firebase ------------------------------------------------------------------------------

    [Fact]
    public async Task Firebase_Send_SendsNothingHereAndTellsTheAppToUseFirebase()
    {
        _settings.Mode = PhoneOtpModes.Firebase;

        var sent = await SendSignUp();

        sent.Provider.Should().Be(PhoneCodeProviders.Firebase);
        sent.Phone.Should().Be(Phone);
        sent.TestCode.Should().BeNull();
        _sender.Sent.Should().BeEmpty();
        _rows.Should().BeEmpty();
    }

    [Fact]
    public async Task Firebase_Check_AProofForTheSameNumber_IsAccepted()
    {
        _settings.Mode = PhoneOtpModes.Firebase;
        _firebase.Setup(f => f.VerifiedPhoneAsync("token", It.IsAny<CancellationToken>())).ReturnsAsync(Phone);

        await Codes().CheckAsync(PhoneVerificationFields.SignUpOwner, Phone, null, "token", CancellationToken.None);
    }

    [Fact]
    public async Task Firebase_Check_AProofForAnotherNumber_IsRefused()
    {
        _settings.Mode = PhoneOtpModes.Firebase;
        _firebase.Setup(f => f.VerifiedPhoneAsync("token", It.IsAny<CancellationToken>())).ReturnsAsync("9000000001");

        var act = () => Codes().CheckAsync(PhoneVerificationFields.SignUpOwner, Phone, null, "token", CancellationToken.None);

        (await Says(act)).Should().Be(PhoneCodes.OtherNumber);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task Firebase_Check_NoProof_AsksForTheCode(string? token)
    {
        _settings.Mode = PhoneOtpModes.Firebase;

        var act = () => Codes().CheckAsync(PhoneVerificationFields.SignUpOwner, Phone, "123456", token, CancellationToken.None);

        (await Says(act)).Should().Be(PhoneCodes.CodeMissing);
    }

    [Fact]
    public async Task Firebase_ConfirmMyPhone_AProofConfirmsTheAccountsNumber()
    {
        _settings.Mode = PhoneOtpModes.Firebase;
        _firebase.Setup(f => f.VerifiedPhoneAsync("token", It.IsAny<CancellationToken>())).ReturnsAsync(Phone);

        var user = await Mine().Handle(new VerifyMyPhoneCommand { Phone = Phone, FirebaseIdToken = "token" }, CancellationToken.None);

        user.PhoneNumber.Should().Be(Phone);
        user.PhoneNumberConfirmed.Should().BeTrue();
    }

    [Theory]
    [InlineData("9847043210", "9847043210")]
    [InlineData("+91 98470 43210", "9847043210")]
    [InlineData("919847043210", "9847043210")]
    [InlineData("09847043210", "9847043210")]
    [InlineData("98470-43210", "9847043210")]
    [InlineData("5847043210", null)]
    [InlineData("98470", null)]
    [InlineData("", null)]
    public void Normalize_ReadsAMobileTypedAnyUsualWay(string typed, string? expected) =>
        PhoneCodes.Normalize(typed).Should().Be(expected);

    // ---- Sign-up --------------------------------------------------------------------------------

    [Fact]
    public async Task SignUpCode_WithTheCheckOff_SaysNoCodeIsNeeded()
    {
        _settings.Mode = PhoneOtpModes.Off;

        var sent = await new SendSignUpCodeCommandHandler(Codes())
            .Handle(new SendSignUpCodeCommand { PhoneNumber = Phone }, CancellationToken.None);

        sent.Required.Should().BeFalse();
        _sender.Sent.Should().BeEmpty();
    }

    // ---- A signed-in account --------------------------------------------------------------------

    [Fact]
    public async Task MyPhone_SaysWhetherTheNumberIsConfirmedAndTheCheckIsOn()
    {
        var mine = await Mine().Handle(new GetMyPhoneQuery(), CancellationToken.None);

        mine.Phone.Should().Be("9037011872");
        mine.Confirmed.Should().BeFalse();
        mine.CheckOn.Should().BeTrue();
    }

    [Fact]
    public async Task ConfirmMyPhone_TheRightCode_ConfirmsTheAccountsNumber()
    {
        await Mine().Handle(new SendMyPhoneCodeCommand { Phone = "90370 11872" }, CancellationToken.None);

        var user = await Mine().Handle(
            new VerifyMyPhoneCommand { Phone = "9037011872", Code = _sender.LastCode! }, CancellationToken.None);

        user.PhoneNumberConfirmed.Should().BeTrue();
        _me.PhoneNumberConfirmed.Should().BeTrue();
    }

    [Fact]
    public async Task ConfirmMyPhone_ADifferentNumber_BecomesTheAccountsConfirmedNumber()
    {
        await Mine().Handle(new SendMyPhoneCodeCommand { Phone = Phone }, CancellationToken.None);

        var user = await Mine().Handle(new VerifyMyPhoneCommand { Phone = Phone, Code = _sender.LastCode! }, CancellationToken.None);

        user.PhoneNumber.Should().Be(Phone);
        user.PhoneNumberConfirmed.Should().BeTrue();
    }

    [Fact]
    public async Task ConfirmMyPhone_AWrongCode_LeavesTheNumberUnconfirmed()
    {
        await Mine().Handle(new SendMyPhoneCodeCommand { Phone = _me.PhoneNumber! }, CancellationToken.None);

        var act = () => Mine().Handle(new VerifyMyPhoneCommand { Phone = _me.PhoneNumber!, Code = Wrong() }, CancellationToken.None);

        (await Says(act)).Should().Be("That code is wrong. 2 tries left.");
        _me.PhoneNumberConfirmed.Should().BeFalse();
    }

    [Fact]
    public async Task SendMyPhoneCode_AnAlreadyConfirmedNumber_SendsNothing()
    {
        _me.PhoneNumberConfirmed = true;

        var sent = await Mine().Handle(new SendMyPhoneCodeCommand { Phone = _me.PhoneNumber! }, CancellationToken.None);

        sent.AlreadyVerified.Should().BeTrue();
        _sender.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task SendMyPhoneCode_ANumberAnotherAccountUses_IsRefusedBeforeAnSmsIsSpent()
    {
        _users.Add(new User { Id = Guid.NewGuid(), PhoneNumber = Phone });

        var act = () => Mine().Handle(new SendMyPhoneCodeCommand { Phone = Phone }, CancellationToken.None);

        (await Says(act)).Should().Be(MyPhoneMessages.Taken);
        _sender.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task SendMyPhoneCode_TheSixthCodeThisHour_SaysWhenToTryAgainInIndiaTime()
    {
        var owner = PhoneVerificationFields.AccountOwner(_me.Id);
        _rows.Add(new PhoneVerification { OwnerKey = owner, Phone = "9000000001", SendWindowStartedAt = _now.AddMinutes(-50), SendsInWindow = 5 });

        var act = () => Mine().Handle(new SendMyPhoneCodeCommand { Phone = _me.PhoneNumber! }, CancellationToken.None);

        // Window began at 9:40 AM India time, so it is free again at 10:40 AM.
        (await Says(act)).Should().Be("You've asked for 5 codes this hour. Try again after 10:40 AM.");
    }

    [Fact]
    public async Task SendMyPhoneCode_WithTheCheckOff_IsRefused()
    {
        _settings.Mode = PhoneOtpModes.Off;

        var act = () => Mine().Handle(new SendMyPhoneCodeCommand { Phone = _me.PhoneNumber! }, CancellationToken.None);

        (await Says(act)).Should().Be(MyPhoneMessages.Off);
    }

    [Theory]
    [InlineData("12345")]
    [InlineData("ravi")]
    public void SendMyPhoneCode_NotAMobile_IsRefusedByTheValidator(string phone) =>
        new SendMyPhoneCodeCommandValidator().Validate(new SendMyPhoneCodeCommand { Phone = phone })
            .Errors.Should().ContainSingle().Which.ErrorMessage.Should().Be(MyPhoneMessages.NotAMobile);

    private string Wrong() => _sender.LastCode == "000000" ? "111111" : "000000";

    private sealed class FakeSender : IPhoneOtpSender
    {
        public bool Shows { get; set; } = true;

        public List<(string Phone, string Code)> Sent { get; } = [];

        public string? LastCode => Sent.Count == 0 ? null : Sent[^1].Code;

        public bool ShowsCode => Shows;

        public Task SendAsync(string phone, string code, CancellationToken cancellationToken)
        {
            Sent.Add((phone, code));
            return Task.CompletedTask;
        }
    }
}
