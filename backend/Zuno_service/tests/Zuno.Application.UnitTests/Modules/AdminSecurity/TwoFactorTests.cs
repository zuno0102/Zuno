using System.Security.Cryptography;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Options;
using Zuno.Application.Common.Security;
using Zuno.Application.Common.Settings;
using Zuno.Application.Modules.AdminSecurity;

namespace Zuno.Application.UnitTests.Modules.AdminSecurity;

public class TotpTests
{
    // RFC 6238 appendix B, SHA1: the 20-byte ASCII secret "12345678901234567890".
    private static readonly byte[] RfcSecret = Encoding.ASCII.GetBytes("12345678901234567890");

    [Theory]
    [InlineData(59L, "94287082")]
    [InlineData(1111111109L, "07081804")]
    [InlineData(1111111111L, "14050471")]
    [InlineData(1234567890L, "89005924")]
    [InlineData(2000000000L, "69279037")]
    [InlineData(20000000000L, "65353130")]
    public void Matches_the_RFC_6238_vectors(long unixSeconds, string eightDigits)
    {
        var step = Totp.StepAt(DateTimeOffset.FromUnixTimeSeconds(unixSeconds));

        Totp.Code(RfcSecret, step, 8).Should().Be(eightDigits);
        Totp.Code(RfcSecret, step).Should().Be(eightDigits[2..], "6 digits are the last 6 of the 8");
    }

    [Fact]
    public void Takes_the_code_of_this_step_and_one_either_side_only()
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1111111111);
        var step = Totp.StepAt(now);

        Totp.Match(RfcSecret, Totp.Code(RfcSecret, step), now, 0).Should().Be(step);
        Totp.Match(RfcSecret, Totp.Code(RfcSecret, step - 1), now, 0).Should().Be(step - 1);
        Totp.Match(RfcSecret, Totp.Code(RfcSecret, step + 1), now, 0).Should().Be(step + 1);
        Totp.Match(RfcSecret, Totp.Code(RfcSecret, step - 2), now, 0).Should().BeNull();
        Totp.Match(RfcSecret, Totp.Code(RfcSecret, step + 2), now, 0).Should().BeNull();
    }

    [Fact]
    public void Refuses_a_code_already_used()
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1234567890);
        var step = Totp.StepAt(now);
        var code = Totp.Code(RfcSecret, step);

        Totp.Match(RfcSecret, code, now, step).Should().BeNull();
        Totp.Match(RfcSecret, code, now, step - 1).Should().Be(step);
    }

    [Theory]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("1234567")]
    [InlineData("abcdef")]
    public void Refuses_anything_but_six_digits(string typed) =>
        Totp.Match(RfcSecret, typed, DateTimeOffset.FromUnixTimeSeconds(59), 0).Should().BeNull();

    [Fact]
    public void Accepts_a_code_typed_with_a_space()
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(59);
        Totp.Match(RfcSecret, "287 082", now, 0).Should().Be(Totp.StepAt(now));
    }

    [Fact]
    public void Makes_an_authenticator_link_with_issuer_and_secret()
    {
        var uri = Totp.OtpauthUri("JBSWY3DPEHPK3PXP", "admin@zuno.test");

        uri.Should().StartWith("otpauth://totp/Zuno%20Admin%3Aadmin%40zuno.test?");
        uri.Should().Contain("secret=JBSWY3DPEHPK3PXP").And.Contain("issuer=Zuno%20Admin")
            .And.Contain("digits=6").And.Contain("period=30").And.Contain("algorithm=SHA1");
    }

    [Fact]
    public void New_secrets_are_20_random_bytes()
    {
        var a = Totp.NewSecret();
        a.Should().HaveCount(20);
        Totp.NewSecret().Should().NotEqual(a);
    }
}

public class Base32Tests
{
    [Theory]
    [InlineData("", "")]
    [InlineData("f", "MY")]
    [InlineData("fo", "MZXQ")]
    [InlineData("foo", "MZXW6")]
    [InlineData("foob", "MZXW6YQ")]
    [InlineData("fooba", "MZXW6YTB")]
    [InlineData("foobar", "MZXW6YTBOI")]
    public void Encodes_the_RFC_4648_vectors(string plain, string encoded)
    {
        Base32.Encode(Encoding.ASCII.GetBytes(plain)).Should().Be(encoded);
        Base32.Decode(encoded).Should().Equal(Encoding.ASCII.GetBytes(plain));
    }

    [Fact]
    public void Reads_a_secret_typed_in_groups_and_lower_case()
    {
        var secret = Totp.NewSecret();
        var encoded = Base32.Encode(secret);
        var typed = string.Join(' ', Enumerable.Range(0, encoded.Length / 4).Select(i => encoded.Substring(i * 4, 4))).ToLowerInvariant();

        encoded.Should().HaveLength(32);
        Base32.Decode(typed).Should().Equal(secret);
    }

    [Fact]
    public void Refuses_letters_outside_the_alphabet() =>
        FluentActions.Invoking(() => Base32.Decode("MZ1W")).Should().Throw<FormatException>();
}

public class TwoFactorSecretsTests
{
    private static TwoFactorSecrets Secrets(string signingKey = "a-signing-key-of-at-least-thirty-two-characters!", string? key = null) =>
        new(Options.Create(new SecuritySettings { TwoFactorKey = key }), Options.Create(new JwtSettings { SigningKey = signingKey }));

    [Fact]
    public void Round_trips_with_the_key_made_from_the_signing_key()
    {
        var secret = Totp.NewSecret();
        var secrets = Secrets();

        var stored = secrets.Protect(secret);

        stored.Should().NotContain(Base32.Encode(secret));
        secrets.Unprotect(stored).Should().Equal(secret);
    }

    [Fact]
    public void Round_trips_with_a_key_of_its_own()
    {
        var secret = Totp.NewSecret();
        var secrets = Secrets(key: Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));

        secrets.Unprotect(secrets.Protect(secret)).Should().Equal(secret);
    }

    [Fact]
    public void Each_copy_is_different()
    {
        var secret = Totp.NewSecret();
        var secrets = Secrets();

        secrets.Protect(secret).Should().NotBe(secrets.Protect(secret));
    }

    [Fact]
    public void A_changed_copy_or_another_key_is_refused()
    {
        var stored = Convert.FromBase64String(Secrets().Protect(Totp.NewSecret()));
        stored[^1] ^= 1;

        FluentActions.Invoking(() => Secrets().Unprotect(Convert.ToBase64String(stored)))
            .Should().Throw<CryptographicException>();
        FluentActions.Invoking(() => Secrets("another-signing-key-of-at-least-thirty-two-chars").Unprotect(Secrets().Protect(Totp.NewSecret())))
            .Should().Throw<CryptographicException>();
    }

    [Fact]
    public void A_key_of_the_wrong_size_is_refused() =>
        FluentActions.Invoking(() => Secrets(key: Convert.ToBase64String(new byte[16])).Protect(Totp.NewSecret()))
            .Should().Throw<InvalidOperationException>();
}

public class SecretHashTests
{
    [Fact]
    public void Backup_codes_are_two_groups_of_five_easy_letters()
    {
        var codes = Enumerable.Range(0, 50).Select(_ => SecretHash.NewRecoveryCode()).ToList();

        codes.Should().AllSatisfy(c => c.Should().MatchRegex("^[abcdefghjkmnpqrstuvwxyz23456789]{5}-[abcdefghjkmnpqrstuvwxyz23456789]{5}$"));
        codes.Distinct().Should().HaveCount(50);
    }

    [Fact]
    public void A_typed_backup_code_is_read_in_any_case_and_spacing() =>
        SecretHash.NormalizeRecoveryCode("  K7MQ2- X9WFA ").Should().Be("k7mq2-x9wfa");

    [Fact]
    public void Tickets_are_random_and_safe_in_a_url()
    {
        var a = SecretHash.NewToken();
        a.Should().MatchRegex("^[A-Za-z0-9_-]{43}$");
        SecretHash.NewToken().Should().NotBe(a);
    }

    [Fact]
    public void Only_a_hash_is_kept() =>
        SecretHash.Of("abc").Should().Be(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("abc")))).And.NotContain("abc");
}

public class AdminSignInRulesTests
{
    [Fact]
    public void The_lock_message_gives_the_time_in_India()
    {
        // 10:10 UTC is 15:40 in India.
        AdminSignIn.LockedMessage(new DateTimeOffset(2026, 12, 3, 10, 10, 0, TimeSpan.Zero))
            .Should().Be("Too many tries. Try again after 3:40 PM.");
    }

    [Fact]
    public void Super_Admins_get_fewer_tries_and_a_longer_lock()
    {
        AdminSignIn.MaxWrongPasswords.Should().Be(3);
        AdminSignIn.MaxWrongCodes.Should().Be(5);
        AdminSignIn.Lockout.Should().Be(TimeSpan.FromMinutes(30));
        AdminSignIn.ChallengeLife.Should().Be(TimeSpan.FromMinutes(5));
        AdminSignIn.RecoveryCodeCount.Should().Be(10);
    }

    [Fact]
    public void Two_step_sign_in_is_on_unless_switched_off() =>
        new SecuritySettings().AdminTwoFactorRequired.Should().BeTrue();
}
