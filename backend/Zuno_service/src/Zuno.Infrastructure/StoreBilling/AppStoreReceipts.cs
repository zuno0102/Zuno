using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Zuno.Application.Common.Interfaces;
using Zuno.Application.Common.Settings;
using Zuno.Domain.Exceptions;

namespace Zuno.Infrastructure.StoreBilling;

/// <summary>
/// Checks App Store purchases the way Apple documents for StoreKit 2: the signed transaction (a JWS)
/// carries its certificate chain; the chain must lead to Apple's root and carry Apple's marker
/// extensions, the signature must verify with the first certificate, and the transaction must be for
/// this app. No Apple secret is needed, only Apple's public root certificate.
/// </summary>
public class AppStoreReceipts(
    IOptions<StoreBillingSettings> settings,
    TimeProvider clock,
    ILogger<AppStoreReceipts> logger,
    X509Certificate2 trustedRoot) : IAppStoreReceipts
{
    public const string NotGenuine = "We couldn't confirm this purchase with the App Store. You won't be charged twice; try again.";

    public const string Revoked = "The App Store refunded or cancelled this purchase.";

    /// <summary>Apple's marker on the certificate that signs App Store data.</summary>
    private const string LeafMarker = "1.2.840.113635.100.6.11.1";

    /// <summary>Apple's marker on the intermediate (Apple Worldwide Developer Relations G6).</summary>
    private const string IntermediateMarker = "1.2.840.113635.100.6.2.1";

    public bool IsConfigured => settings.Value.AppStore.Enabled;

    public StoreReceipt Verify(string signedTransaction)
    {
        var transaction = ReadTransaction(signedTransaction);
        if (transaction.RevokedAt is not null)
        {
            throw new DomainException(Revoked);
        }

        return transaction.Receipt;
    }

    public AppStoreNotification ReadNotification(string signedPayload)
    {
        using var payload = JsonDocument.Parse(VerifiedPayload(signedPayload));
        var root = payload.RootElement;
        var type = Text(root, "notificationType") ?? string.Empty;
        var signedAt = Millis(root, "signedDate") ?? clock.GetUtcNow();

        StoreReceipt? receipt = null;
        if (root.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object)
        {
            CheckApp(Text(data, "bundleId"), Text(data, "environment"));
            if (Text(data, "signedTransactionInfo") is { Length: > 0 } signedTransaction)
            {
                receipt = ReadTransaction(signedTransaction).Receipt;
            }
        }

        return new AppStoreNotification(type, Text(root, "subtype"), receipt, signedAt);
    }

    private (StoreReceipt Receipt, DateTimeOffset? RevokedAt) ReadTransaction(string signedTransaction)
    {
        using var payload = JsonDocument.Parse(VerifiedPayload(signedTransaction));
        var root = payload.RootElement;
        CheckApp(Text(root, "bundleId"), Text(root, "environment"));

        var transactionId = Text(root, "transactionId");
        var productId = Text(root, "productId");
        if (string.IsNullOrEmpty(transactionId) || string.IsNullOrEmpty(productId))
        {
            throw new DomainException(NotGenuine);
        }

        return (new StoreReceipt(transactionId, productId, Millis(root, "purchaseDate") ?? clock.GetUtcNow()),
            Millis(root, "revocationDate"));
    }

    private void CheckApp(string? bundleId, string? environment)
    {
        var options = settings.Value.AppStore;
        if (!string.Equals(bundleId, options.BundleId, StringComparison.Ordinal))
        {
            logger.LogWarning("An App Store purchase for another app ({BundleId}) was refused.", bundleId);
            throw new DomainException(NotGenuine);
        }

        if (string.Equals(environment, "Sandbox", StringComparison.Ordinal) && !options.AllowSandbox)
        {
            logger.LogWarning("A sandbox App Store purchase was refused (AllowSandbox is off).");
            throw new DomainException(NotGenuine);
        }
    }

    /// <summary>The JWS payload, once the chain and the signature check out. Throws otherwise.</summary>
    private byte[] VerifiedPayload(string jws)
    {
        var parts = (jws ?? string.Empty).Split('.');
        if (parts.Length != 3)
        {
            throw new DomainException(NotGenuine);
        }

        try
        {
            using var header = JsonDocument.Parse(Base64UrlEncoder.DecodeBytes(parts[0]));
            if (Text(header.RootElement, "alg") != "ES256"
                || !header.RootElement.TryGetProperty("x5c", out var x5c) || x5c.GetArrayLength() < 2)
            {
                throw new DomainException(NotGenuine);
            }

            var certificates = x5c.EnumerateArray()
                .Select(c => X509CertificateLoader.LoadCertificate(Convert.FromBase64String(c.GetString()!)))
                .ToList();
            try
            {
                var leaf = certificates[0];
                if (!ChainsToApple(leaf, certificates.Skip(1)))
                {
                    throw new DomainException(NotGenuine);
                }

                using var key = leaf.GetECDsaPublicKey() ?? throw new DomainException(NotGenuine);
                var signed = Encoding.ASCII.GetBytes($"{parts[0]}.{parts[1]}");
                if (!key.VerifyData(signed, Base64UrlEncoder.DecodeBytes(parts[2]), HashAlgorithmName.SHA256))
                {
                    throw new DomainException(NotGenuine);
                }

                return Base64UrlEncoder.DecodeBytes(parts[1]);
            }
            finally
            {
                certificates.ForEach(c => c.Dispose());
            }
        }
        catch (Exception exception) when (exception is FormatException or JsonException or CryptographicException or ArgumentException)
        {
            logger.LogWarning("An App Store signed payload could not be read: {Reason}", exception.GetType().Name);
            throw new DomainException(NotGenuine);
        }
    }

    private bool ChainsToApple(X509Certificate2 leaf, IEnumerable<X509Certificate2> rest)
    {
        using var chain = new X509Chain();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        chain.ChainPolicy.CustomTrustStore.Add(trustedRoot);
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        chain.ChainPolicy.VerificationTime = clock.GetUtcNow().UtcDateTime;
        foreach (var certificate in rest)
        {
            chain.ChainPolicy.ExtraStore.Add(certificate);
        }

        if (!chain.Build(leaf) || chain.ChainElements.Count < 3)
        {
            return false;
        }

        // The chain must end at the trusted root itself, with Apple's markers on the leaf and intermediate.
        var elements = chain.ChainElements;
        return elements[^1].Certificate.RawData.AsSpan().SequenceEqual(trustedRoot.RawData)
            && HasMarker(elements[0].Certificate, LeafMarker)
            && HasMarker(elements[1].Certificate, IntermediateMarker);
    }

    private static bool HasMarker(X509Certificate2 certificate, string oid) =>
        certificate.Extensions.Any(e => e.Oid?.Value == oid);

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static DateTimeOffset? Millis(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number
            ? DateTimeOffset.FromUnixTimeMilliseconds(value.GetInt64())
            : null;
}
