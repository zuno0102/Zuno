using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Zuno.Application.Common.Interfaces;
using Zuno.Application.Common.Settings;
using Zuno.Application.Modules.Authentication.PhoneCheck;
using Zuno.Domain.Exceptions;

namespace Zuno.Infrastructure.Services;

/// <summary>
/// Checks a Firebase ID token the way Google documents it: signed (RS256) by one of Google's current
/// keys, issued by and for this Firebase project, not expired, and recent enough. What it proves is
/// the <c>phone_number</c> in it, which Firebase only writes after the right SMS code was typed.
/// </summary>
/// <remarks>
/// Google's public keys are fetched and kept until the time Google says they last, and fetched again
/// at once when a token names a key not seen yet (Google rotates them). Only public keys are used:
/// the server holds no Firebase secret.
/// </remarks>
public class FirebasePhoneProof(
    HttpClient http,
    IOptions<PhoneOtpSettings> settings,
    TimeProvider clock,
    ILogger<FirebasePhoneProof> logger) : IFirebasePhoneProof
{
    public const string KeysUrl = "https://www.googleapis.com/service_accounts/v1/jwk/securetoken@system.gserviceaccount.com";

    public const string NotConfirmed = "We couldn't confirm your mobile number. Tap Resend and enter the new code.";

    public const string CouldNotCheck = "We couldn't check the code just now. Try again in a minute.";

    private static readonly TimeSpan DefaultKeyLife = TimeSpan.FromHours(1);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private JsonWebKeySet? _keys;
    private DateTimeOffset _keysUntil;

    public async Task<string> VerifiedPhoneAsync(string idToken, CancellationToken cancellationToken)
    {
        var options = settings.Value;
        var projectId = options.FirebaseProjectId;
        if (string.IsNullOrWhiteSpace(idToken) || string.IsNullOrWhiteSpace(projectId))
        {
            throw new DomainException(NotConfirmed);
        }

        var result = await ValidateAsync(idToken, projectId, await KeysAsync(refresh: false, cancellationToken));

        // A key Google started using since the last fetch: fetch again once, then decide.
        if (!result.IsValid && result.Exception is SecurityTokenSignatureKeyNotFoundException)
        {
            result = await ValidateAsync(idToken, projectId, await KeysAsync(refresh: true, cancellationToken));
        }

        if (!result.IsValid)
        {
            logger.LogWarning("A Firebase phone proof was refused: {Reason}", result.Exception?.GetType().Name);
            throw new DomainException(NotConfirmed);
        }

        // When the code was typed. An old token would let a proof made long ago confirm a number now.
        var signedInAt = result.Claims.TryGetValue("auth_time", out var authTime) && authTime is not null
            ? DateTimeOffset.FromUnixTimeSeconds(Convert.ToInt64(authTime, System.Globalization.CultureInfo.InvariantCulture))
            : DateTimeOffset.MinValue;
        if (clock.GetUtcNow() - signedInAt > TimeSpan.FromMinutes(options.FirebaseProofMinutes))
        {
            throw new DomainException(NotConfirmed);
        }

        var phone = result.Claims.TryGetValue("phone_number", out var claimed) ? PhoneCodes.Normalize(claimed?.ToString()) : null;
        return phone ?? throw new DomainException(NotConfirmed);
    }

    private Task<TokenValidationResult> ValidateAsync(string idToken, string projectId, JsonWebKeySet keys) =>
        new JsonWebTokenHandler().ValidateTokenAsync(idToken, new TokenValidationParameters
        {
            ValidIssuer = $"https://securetoken.google.com/{projectId}",
            ValidAudience = projectId,
            IssuerSigningKeys = keys.GetSigningKeys(),
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(2),
            RequireSignedTokens = true,
            RequireExpirationTime = true,
        });

    private async Task<JsonWebKeySet> KeysAsync(bool refresh, CancellationToken cancellationToken)
    {
        if (!refresh && _keys is { } cached && clock.GetUtcNow() < _keysUntil)
        {
            return cached;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (!refresh && _keys is { } fresh && clock.GetUtcNow() < _keysUntil)
            {
                return fresh;
            }

            using var response = await http.GetAsync(KeysUrl, cancellationToken);
            response.EnsureSuccessStatusCode();
            _keys = new JsonWebKeySet(await response.Content.ReadAsStringAsync(cancellationToken));
            _keysUntil = clock.GetUtcNow() + (response.Headers.CacheControl?.MaxAge ?? DefaultKeyLife);
            return _keys;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or ArgumentException)
        {
            logger.LogWarning(exception, "Google's Firebase signing keys could not be fetched.");

            // A stale set still checks a token signed by a key Google has not retired yet.
            return _keys ?? throw new DomainException(CouldNotCheck);
        }
        finally
        {
            _gate.Release();
        }
    }
}
