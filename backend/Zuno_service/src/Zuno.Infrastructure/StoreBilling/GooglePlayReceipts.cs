using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Zuno.Application.Common.Interfaces;
using Zuno.Application.Common.Settings;
using Zuno.Domain.Exceptions;

namespace Zuno.Infrastructure.StoreBilling;

/// <summary>
/// Checks Google Play purchases with the Google Play Developer API, signed in as a service account.
/// </summary>
/// <remarks>
/// The OAuth exchange is the documented service-account flow done by hand: a JWT signed with the
/// account's key is traded for an access token. The token libraries the server already uses do the
/// signing, so the large Google API client library is not needed for these three calls.
/// </remarks>
public class GooglePlayReceipts(
    HttpClient http,
    IOptions<StoreBillingSettings> settings,
    TimeProvider clock,
    ILogger<GooglePlayReceipts> logger) : IGooglePlayReceipts
{
    public const string ApiBase = "https://androidpublisher.googleapis.com/androidpublisher/v3/applications/";

    public const string Scope = "https://www.googleapis.com/auth/androidpublisher";

    public const string CouldNotCheck = "We couldn't check this purchase with Google Play just now. You won't be charged twice; try again in a minute.";

    public const string NotFound = "Google Play has no record of this purchase.";

    public const string Pending = "This payment is still pending with Google Play. Your purchase starts as soon as it completes.";

    public const string Cancelled = "Google Play cancelled this purchase. You were not charged.";

    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _accessToken;
    private DateTimeOffset _accessTokenUntil;

    public bool IsConfigured => settings.Value.GooglePlay.IsConfigured;

    private string Package => settings.Value.GooglePlay.PackageName;

    public async Task<StoreReceipt> VerifyAsync(string productId, string purchaseToken, CancellationToken cancellationToken)
    {
        var url = $"{ApiBase}{Uri.EscapeDataString(Package)}/purchases/products/{Uri.EscapeDataString(productId)}/tokens/{Uri.EscapeDataString(purchaseToken)}";
        using var response = await SendAsync(HttpMethod.Get, url, cancellationToken);
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone or HttpStatusCode.BadRequest)
        {
            throw new DomainException(NotFound);
        }

        await EnsureOkAsync(response, "check a purchase", cancellationToken);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        var root = body.RootElement;

        // 0 purchased, 1 cancelled, 2 pending.
        switch (Number(root, "purchaseState"))
        {
            case 0:
                break;
            case 2:
                throw new DomainException(Pending);
            default:
                throw new DomainException(Cancelled);
        }

        // A consumable's order id is unique per purchase; a test purchase may have none, so the token stands in.
        var orderId = Text(root, "orderId") is { Length: > 0 } id ? id : $"token:{Hash(purchaseToken)}";
        var purchasedAt = long.TryParse(Text(root, "purchaseTimeMillis"), out var millis)
            ? DateTimeOffset.FromUnixTimeMilliseconds(millis)
            : clock.GetUtcNow();
        return new StoreReceipt(orderId, Text(root, "productId") ?? productId, purchasedAt);
    }

    public async Task ConsumeAsync(string productId, string purchaseToken, CancellationToken cancellationToken)
    {
        var url = $"{ApiBase}{Uri.EscapeDataString(Package)}/purchases/products/{Uri.EscapeDataString(productId)}/tokens/{Uri.EscapeDataString(purchaseToken)}:consume";
        using var response = await SendAsync(HttpMethod.Post, url, cancellationToken);
        await EnsureOkAsync(response, "consume a purchase", cancellationToken);
    }

    public async Task<IReadOnlyList<VoidedPurchase>> VoidedSinceAsync(DateTimeOffset since, CancellationToken cancellationToken)
    {
        var voided = new List<VoidedPurchase>();
        string? pageToken = null;
        do
        {
            var url = $"{ApiBase}{Uri.EscapeDataString(Package)}/purchases/voidedpurchases?startTime={since.ToUnixTimeMilliseconds()}&maxResults=1000"
                + (pageToken is null ? string.Empty : $"&token={Uri.EscapeDataString(pageToken)}");
            using var response = await SendAsync(HttpMethod.Get, url, cancellationToken);
            await EnsureOkAsync(response, "list refunds", cancellationToken);
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            var root = body.RootElement;
            if (root.TryGetProperty("voidedPurchases", out var items))
            {
                foreach (var item in items.EnumerateArray())
                {
                    if (Text(item, "purchaseToken") is not { Length: > 0 } token)
                    {
                        continue;
                    }

                    var at = long.TryParse(Text(item, "voidedTimeMillis"), out var ms)
                        ? DateTimeOffset.FromUnixTimeMilliseconds(ms)
                        : clock.GetUtcNow();
                    voided.Add(new VoidedPurchase(token, Text(item, "orderId"), at));
                }
            }

            pageToken = root.TryGetProperty("tokenPagination", out var page) ? Text(page, "nextPageToken") : null;
        }
        while (!string.IsNullOrEmpty(pageToken));

        return voided;
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(method, url);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await AccessTokenAsync(cancellationToken));
            if (method == HttpMethod.Post)
            {
                request.Content = new StringContent(string.Empty);
            }

            return await http.SendAsync(request, cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(exception, "Google Play could not be reached.");
            throw new DomainException(CouldNotCheck);
        }
    }

    private async Task EnsureOkAsync(HttpResponseMessage response, string what, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        logger.LogWarning("Google Play refused to {What}: {Status} {Body}", what, (int)response.StatusCode, body.Length > 300 ? body[..300] : body);
        throw new DomainException(CouldNotCheck);
    }

    /// <summary>The service account's access token, kept until a minute before it lapses.</summary>
    private async Task<string> AccessTokenAsync(CancellationToken cancellationToken)
    {
        if (_accessToken is { } cached && clock.GetUtcNow() < _accessTokenUntil)
        {
            return cached;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_accessToken is { } fresh && clock.GetUtcNow() < _accessTokenUntil)
            {
                return fresh;
            }

            var account = ServiceAccount.Parse(settings.Value.GooglePlay.ServiceAccountJson);
            using var rsa = RSA.Create();
            rsa.ImportFromPem(account.PrivateKey);
            var now = clock.GetUtcNow();
            var assertion = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
            {
                Issuer = account.ClientEmail,
                Audience = account.TokenUri,
                IssuedAt = now.UtcDateTime,
                NotBefore = now.UtcDateTime,
                Expires = now.AddHours(1).UtcDateTime,
                Claims = new Dictionary<string, object> { ["scope"] = Scope },
                SigningCredentials = new SigningCredentials(
                    new RsaSecurityKey(rsa.ExportParameters(true)) { KeyId = account.PrivateKeyId }, SecurityAlgorithms.RsaSha256),
            });

            using var response = await http.PostAsync(account.TokenUri, new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "urn:ietf:params:oauth:grant-type:jwt-bearer",
                ["assertion"] = assertion,
            }), cancellationToken);
            await EnsureOkAsync(response, "sign in the service account", cancellationToken);
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            _accessToken = Text(body.RootElement, "access_token") ?? throw new DomainException(CouldNotCheck);
            _accessTokenUntil = now.AddSeconds((Number(body.RootElement, "expires_in") ?? 3600) - 60);
            return _accessToken;
        }
        finally
        {
            _gate.Release();
        }
    }

    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(value)))[..32];

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static int? Number(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetInt32() : null;

    /// <summary>The fields of a Google service-account key file this needs.</summary>
    private sealed record ServiceAccount(string ClientEmail, string PrivateKey, string? PrivateKeyId, string TokenUri)
    {
        public static ServiceAccount Parse(string? json)
        {
            using var document = JsonDocument.Parse(json ?? "{}");
            var root = document.RootElement;
            return new ServiceAccount(
                Text(root, "client_email") ?? throw new InvalidOperationException("The Google Play service account has no client_email."),
                Text(root, "private_key") ?? throw new InvalidOperationException("The Google Play service account has no private_key."),
                Text(root, "private_key_id"),
                Text(root, "token_uri") ?? "https://oauth2.googleapis.com/token");
        }
    }
}
