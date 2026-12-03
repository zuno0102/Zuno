using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Zuno.Application.Common.Settings;

namespace Zuno.Application.Common.Security;

/// <summary>The Super Admin's second sign-in step (section <c>Security</c>).</summary>
public class SecuritySettings
{
    public const string SectionName = "Security";

    /// <summary>
    /// Whether a Super Admin must enter an authenticator-app code after the password. On by default.
    /// Turn it off (Render: <c>Security__AdminTwoFactorRequired=false</c>) only to get back in after
    /// losing both the phone and the backup codes, then turn it on again.
    /// </summary>
    public bool AdminTwoFactorRequired { get; set; } = true;

    /// <summary>
    /// The key the authenticator secrets are encrypted with: 32 random bytes, base64. A secret, set in
    /// the host's environment. When empty, a key is derived from the JWT signing key instead, which is
    /// also secret and always set; a separate key is better, so the two can be changed apart.
    /// </summary>
    public string? TwoFactorKey { get; set; }
}

/// <summary>
/// Time-based one-time codes (RFC 6238): 6 digits, a new one every 30 seconds, HMAC-SHA1. The same
/// codes Google Authenticator and Microsoft Authenticator show.
/// </summary>
public static class Totp
{
    public const int Digits = 6;
    public const int StepSeconds = 30;

    public static long StepAt(DateTimeOffset at) => at.ToUnixTimeSeconds() / StepSeconds;

    /// <summary>The code for one 30-second step.</summary>
    public static string Code(byte[] secret, long step, int digits = Digits)
    {
        Span<byte> counter = stackalloc byte[8];
        for (var i = 7; i >= 0; i--)
        {
            counter[i] = (byte)(step & 0xFF);
            step >>= 8;
        }

        var hash = HMACSHA1.HashData(secret, counter);
        var offset = hash[^1] & 0x0F;
        var binary = ((hash[offset] & 0x7F) << 24) | (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3];
        var modulo = (int)Math.Pow(10, digits);
        return (binary % modulo).ToString(new string('0', digits), System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// The step a code matches: this one or the one either side (a phone clock a little off), and
    /// never one already used. Null when it matches none.
    /// </summary>
    public static long? Match(byte[] secret, string code, DateTimeOffset now, long lastUsedStep)
    {
        var typed = new string((code ?? string.Empty).Where(char.IsAsciiDigit).ToArray());
        if (typed.Length != Digits)
        {
            return null;
        }

        var current = StepAt(now);
        for (var step = current - 1; step <= current + 1; step++)
        {
            if (step > lastUsedStep && CryptographicOperations.FixedTimeEquals(
                    Encoding.ASCII.GetBytes(Code(secret, step)), Encoding.ASCII.GetBytes(typed)))
            {
                return step;
            }
        }

        return null;
    }

    public static byte[] NewSecret() => RandomNumberGenerator.GetBytes(20);

    /// <summary>The address an authenticator app reads (as a QR code or a link) to add the account.</summary>
    public static string OtpauthUri(string base32Secret, string account) =>
        $"otpauth://totp/{Uri.EscapeDataString("Zuno Admin:" + account)}?secret={base32Secret}&issuer=Zuno%20Admin&algorithm=SHA1&digits={Digits}&period={StepSeconds}";
}

/// <summary>Base32 (RFC 4648, no padding): how authenticator apps take a secret typed by hand.</summary>
public static class Base32
{
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    public static string Encode(byte[] data)
    {
        var output = new StringBuilder((data.Length * 8 + 4) / 5);
        int buffer = 0, bits = 0;
        foreach (var b in data)
        {
            buffer = (buffer << 8) | b;
            bits += 8;
            while (bits >= 5)
            {
                output.Append(Alphabet[(buffer >> (bits - 5)) & 31]);
                bits -= 5;
            }
        }

        if (bits > 0)
        {
            output.Append(Alphabet[(buffer << (5 - bits)) & 31]);
        }

        return output.ToString();
    }

    public static byte[] Decode(string text)
    {
        var clean = text.ToUpperInvariant().Where(c => c is not ('=' or ' ' or '-')).ToArray();
        var output = new List<byte>(clean.Length * 5 / 8);
        int buffer = 0, bits = 0;
        foreach (var c in clean)
        {
            var value = Alphabet.IndexOf(c);
            if (value < 0)
            {
                throw new FormatException("Not base32.");
            }

            buffer = (buffer << 5) | value;
            bits += 5;
            if (bits >= 8)
            {
                output.Add((byte)((buffer >> (bits - 8)) & 0xFF));
                bits -= 8;
            }
        }

        return [.. output];
    }
}

/// <summary>
/// Encrypts the authenticator secrets at rest (AES-GCM), so a copy of the database alone can't make
/// a Super Admin's codes.
/// </summary>
public class TwoFactorSecrets(IOptions<SecuritySettings> security, IOptions<JwtSettings> jwt)
{
    private const int NonceSize = 12;
    private const int TagSize = 16;

    public string Protect(byte[] secret)
    {
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var cipher = new byte[secret.Length];
        var tag = new byte[TagSize];
        using var aes = new AesGcm(Key(), TagSize);
        aes.Encrypt(nonce, secret, cipher, tag);
        return Convert.ToBase64String([.. nonce, .. tag, .. cipher]);
    }

    public byte[] Unprotect(string protectedSecret)
    {
        var all = Convert.FromBase64String(protectedSecret);
        var nonce = all.AsSpan(0, NonceSize);
        var tag = all.AsSpan(NonceSize, TagSize);
        var cipher = all.AsSpan(NonceSize + TagSize);
        var plain = new byte[cipher.Length];
        using var aes = new AesGcm(Key(), TagSize);
        aes.Decrypt(nonce, cipher, tag, plain);
        return plain;
    }

    private byte[] Key()
    {
        var configured = security.Value.TwoFactorKey;
        if (!string.IsNullOrWhiteSpace(configured))
        {
            var bytes = Convert.FromBase64String(configured);
            if (bytes.Length != 32)
            {
                throw new InvalidOperationException("Security:TwoFactorKey must be 32 bytes, base64.");
            }

            return bytes;
        }

        // Derived from the JWT signing key, which every environment has and keeps secret.
        return HKDF.DeriveKey(HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(jwt.Value.SigningKey), 32,
            info: Encoding.UTF8.GetBytes("zuno-two-factor-secret"));
    }
}

/// <summary>One-way hashes for the single-use tickets and backup codes: only these are stored.</summary>
public static class SecretHash
{
    public static string Of(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value.Trim())));

    /// <summary>A random URL-safe token, for a sign-in ticket.</summary>
    public static string NewToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>A backup code a person can type: two groups of 5 letters and digits, like "k7mq2-x9wfa".</summary>
    public static string NewRecoveryCode()
    {
        const string chars = "abcdefghjkmnpqrstuvwxyz23456789";
        Span<char> code = stackalloc char[11];
        for (var i = 0; i < 11; i++)
        {
            code[i] = i == 5 ? '-' : chars[RandomNumberGenerator.GetInt32(chars.Length)];
        }

        return new string(code);
    }

    /// <summary>A typed backup code in its stored form: lower case, no spaces.</summary>
    public static string NormalizeRecoveryCode(string typed) =>
        new string(typed.Trim().ToLowerInvariant().Where(c => !char.IsWhiteSpace(c)).ToArray());
}
