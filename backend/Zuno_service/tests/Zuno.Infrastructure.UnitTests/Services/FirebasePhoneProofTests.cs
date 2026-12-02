using System.Net;
using System.Security.Claims;
using System.Security.Cryptography;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Zuno.Application.Common.Settings;
using Zuno.Domain.Exceptions;
using Zuno.Infrastructure.Services;

namespace Zuno.Infrastructure.UnitTests.Services;

/// <summary>
/// Google's proof that a number was confirmed: only a token signed by Google's key, for this
/// project, fresh, and naming a phone is accepted. A key made here stands in for Google's.
/// </summary>
public class FirebasePhoneProofTests
{
    private const string Project = "zuno-test";

    private readonly RSA _google = RSA.Create(2048);
    private readonly RSA _stranger = RSA.Create(2048);
    private readonly KeysHandler _keys;

    public FirebasePhoneProofTests() => _keys = new KeysHandler(Jwks(_google, "key-1"));

    private FirebasePhoneProof Proof() => new(
        new HttpClient(_keys),
        Options.Create(new PhoneOtpSettings { Mode = PhoneOtpModes.Firebase, FirebaseProjectId = Project }),
        TimeProvider.System,
        NullLogger<FirebasePhoneProof>.Instance);

    private string Token(
        RSA? key = null,
        string kid = "key-1",
        string project = Project,
        string? phone = "+919847043210",
        DateTimeOffset? signedInAt = null,
        DateTimeOffset? expires = null)
    {
        var now = DateTimeOffset.UtcNow;
        var claims = new Dictionary<string, object>
        {
            ["auth_time"] = (signedInAt ?? now.AddMinutes(-1)).ToUnixTimeSeconds(),
            ["sub"] = "firebase-user",
        };
        if (phone is not null)
        {
            claims["phone_number"] = phone;
        }

        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = $"https://securetoken.google.com/{project}",
            Audience = project,
            Claims = claims,
            IssuedAt = now.AddMinutes(-1).UtcDateTime,
            NotBefore = now.AddMinutes(-1).UtcDateTime,
            Expires = (expires ?? now.AddMinutes(50)).UtcDateTime,
            SigningCredentials = new SigningCredentials(
                new RsaSecurityKey(key ?? _google) { KeyId = kid }, SecurityAlgorithms.RsaSha256),
        });
    }

    private async Task<string> Refused(string token)
    {
        var act = () => Proof().VerifiedPhoneAsync(token, CancellationToken.None);
        return (await act.Should().ThrowAsync<DomainException>()).Which.Message;
    }

    [Fact]
    public async Task AGenuineProof_GivesTheTenDigitMobile()
    {
        var phone = await Proof().VerifiedPhoneAsync(Token(), CancellationToken.None);

        phone.Should().Be("9847043210");
    }

    [Fact]
    public async Task AProofSignedByAnotherKey_IsRefused() =>
        (await Refused(Token(key: _stranger))).Should().Be(FirebasePhoneProof.NotConfirmed);

    [Fact]
    public async Task AProofForAnotherFirebaseProject_IsRefused() =>
        (await Refused(Token(project: "someone-else"))).Should().Be(FirebasePhoneProof.NotConfirmed);

    [Fact]
    public async Task AnExpiredProof_IsRefused() =>
        (await Refused(Token(expires: DateTimeOffset.UtcNow.AddMinutes(-10)))).Should().Be(FirebasePhoneProof.NotConfirmed);

    [Fact]
    public async Task AProofFromACodeTypedLongAgo_IsRefused() =>
        (await Refused(Token(signedInAt: DateTimeOffset.UtcNow.AddMinutes(-30)))).Should().Be(FirebasePhoneProof.NotConfirmed);

    [Fact]
    public async Task AProofWithNoPhone_IsRefused() =>
        (await Refused(Token(phone: null))).Should().Be(FirebasePhoneProof.NotConfirmed);

    [Fact]
    public async Task NotAToken_IsRefused() =>
        (await Refused("not-a-token")).Should().Be(FirebasePhoneProof.NotConfirmed);

    [Fact]
    public async Task AKeyGoogleJustStartedUsing_IsFetchedAgainOnce()
    {
        var proof = Proof();
        await proof.VerifiedPhoneAsync(Token(), CancellationToken.None);

        // Google rotates: the next token names a key the cached set does not have.
        var rotated = RSA.Create(2048);
        _keys.Body = Jwks(rotated, "key-2");

        var phone = await proof.VerifiedPhoneAsync(Token(key: rotated, kid: "key-2"), CancellationToken.None);

        phone.Should().Be("9847043210");
        _keys.Fetches.Should().Be(2);
    }

    [Fact]
    public async Task KeysAreKeptBetweenChecks()
    {
        var proof = Proof();

        await proof.VerifiedPhoneAsync(Token(), CancellationToken.None);
        await proof.VerifiedPhoneAsync(Token(), CancellationToken.None);

        _keys.Fetches.Should().Be(1);
    }

    [Fact]
    public async Task GoogleUnreachableWithNoKeysYet_SaysTryAgain()
    {
        _keys.Fail = true;

        (await Refused(Token())).Should().Be(FirebasePhoneProof.CouldNotCheck);
    }

    private static string Jwks(RSA key, string kid)
    {
        var p = key.ExportParameters(false);
        return $$"""{"keys":[{"kty":"RSA","alg":"RS256","use":"sig","kid":"{{kid}}","n":"{{Base64UrlEncoder.Encode(p.Modulus)}}","e":"{{Base64UrlEncoder.Encode(p.Exponent)}}"}]}""";
    }

    private sealed class KeysHandler(string body) : HttpMessageHandler
    {
        public string Body { get; set; } = body;

        public bool Fail { get; set; }

        public int Fetches { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Fetches++;
            if (Fail)
            {
                throw new HttpRequestException("offline");
            }

            request.RequestUri!.ToString().Should().Be(FirebasePhoneProof.KeysUrl);
            var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Body) };
            response.Headers.CacheControl = new System.Net.Http.Headers.CacheControlHeaderValue { MaxAge = TimeSpan.FromHours(6), Public = true };
            return Task.FromResult(response);
        }
    }
}
