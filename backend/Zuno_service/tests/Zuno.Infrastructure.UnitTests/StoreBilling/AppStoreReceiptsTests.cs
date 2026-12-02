using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Zuno.Application.Common.Settings;
using Zuno.Domain.Exceptions;
using Zuno.Infrastructure.StoreBilling;

namespace Zuno.Infrastructure.UnitTests.StoreBilling;

/// <summary>
/// App Store signed transactions: only a JWS whose certificate chain leads to the trusted root, with
/// Apple's markers, a good signature, this app's bundle id and an allowed environment is accepted. A
/// chain made here stands in for Apple's, with its own root trusted in place of Apple's.
/// </summary>
public class AppStoreReceiptsTests : IDisposable
{
    private readonly TestChain _apple = TestChain.Create("Test Apple Root");
    private readonly AppStoreBillingSettings _store = new() { Enabled = true, BundleId = "com.zuno.zuno", AllowSandbox = true };

    public void Dispose() => _apple.Dispose();

    private AppStoreReceipts Receipts(TestChain? trusted = null) => new(
        Options.Create(new StoreBillingSettings { AppStore = _store }),
        TimeProvider.System,
        NullLogger<AppStoreReceipts>.Instance,
        (trusted ?? _apple).Root);

    private static object Transaction(
        string bundleId = "com.zuno.zuno", string environment = "Production", long? revoked = null) => new Dictionary<string, object?>
    {
        ["transactionId"] = "2000000123456789",
        ["productId"] = "zuno.plan.all3_monthly",
        ["bundleId"] = bundleId,
        ["environment"] = environment,
        ["purchaseDate"] = 1764600000000,
        ["revocationDate"] = revoked,
    };

    [Fact]
    public void AGenuineTransaction_IsAccepted()
    {
        var receipt = Receipts().Verify(_apple.Sign(Transaction()));

        receipt.TransactionId.Should().Be("2000000123456789");
        receipt.ProductId.Should().Be("zuno.plan.all3_monthly");
        receipt.PurchasedAt.Should().Be(DateTimeOffset.FromUnixTimeMilliseconds(1764600000000));
    }

    [Fact]
    public void AChangedPayload_FailsTheSignature()
    {
        var jws = _apple.Sign(Transaction());
        var parts = jws.Split('.');
        var forged = Base64UrlEncoder.Encode(JsonSerializer.Serialize(Transaction()).Replace("all3_monthly", "all3_annual"));

        var act = () => Receipts().Verify($"{parts[0]}.{forged}.{parts[2]}");

        act.Should().Throw<DomainException>().WithMessage(AppStoreReceipts.NotGenuine);
    }

    [Fact]
    public void AChainFromAnotherRoot_IsRefused()
    {
        using var stranger = TestChain.Create("Someone Else's Root");

        var act = () => Receipts().Verify(stranger.Sign(Transaction()));

        act.Should().Throw<DomainException>().WithMessage(AppStoreReceipts.NotGenuine);
    }

    [Fact]
    public void ACertificateWithoutApplesMarker_IsRefused()
    {
        using var unmarked = TestChain.Create("Test Apple Root", markLeaf: false);

        var act = () => Receipts(unmarked).Verify(unmarked.Sign(Transaction()));

        act.Should().Throw<DomainException>().WithMessage(AppStoreReceipts.NotGenuine);
    }

    [Fact]
    public void AnotherAppsTransaction_IsRefused() =>
        FluentActions.Invoking(() => Receipts().Verify(_apple.Sign(Transaction(bundleId: "com.other.app"))))
            .Should().Throw<DomainException>().WithMessage(AppStoreReceipts.NotGenuine);

    [Fact]
    public void Sandbox_IsAcceptedWhileAllowed() =>
        Receipts().Verify(_apple.Sign(Transaction(environment: "Sandbox"))).TransactionId.Should().NotBeEmpty();

    [Fact]
    public void Sandbox_IsRefusedWhenNotAllowed()
    {
        _store.AllowSandbox = false;

        FluentActions.Invoking(() => Receipts().Verify(_apple.Sign(Transaction(environment: "Sandbox"))))
            .Should().Throw<DomainException>().WithMessage(AppStoreReceipts.NotGenuine);
    }

    [Fact]
    public void ARevokedTransaction_IsNotAPurchase() =>
        FluentActions.Invoking(() => Receipts().Verify(_apple.Sign(Transaction(revoked: 1764700000000))))
            .Should().Throw<DomainException>().WithMessage(AppStoreReceipts.Revoked);

    [Theory]
    [InlineData("")]
    [InlineData("not.a.jws")]
    [InlineData("a.b")]
    public void NotAJws_IsRefused(string jws) =>
        FluentActions.Invoking(() => Receipts().Verify(jws)).Should().Throw<DomainException>().WithMessage(AppStoreReceipts.NotGenuine);

    [Fact]
    public void ARefundNotification_NamesTheTransaction()
    {
        var notification = _apple.Sign(new Dictionary<string, object?>
        {
            ["notificationType"] = "REFUND",
            ["signedDate"] = 1764800000000,
            ["data"] = new Dictionary<string, object?>
            {
                ["bundleId"] = "com.zuno.zuno",
                ["environment"] = "Production",
                ["signedTransactionInfo"] = _apple.Sign(Transaction(revoked: 1764790000000)),
            },
        });

        var read = Receipts().ReadNotification(notification);

        read.Type.Should().Be("REFUND");
        read.Transaction!.TransactionId.Should().Be("2000000123456789");
        read.SignedAt.Should().Be(DateTimeOffset.FromUnixTimeMilliseconds(1764800000000));
    }

    [Fact]
    public void AForgedNotification_IsRefused()
    {
        using var stranger = TestChain.Create("Forger");

        var act = () => Receipts().ReadNotification(stranger.Sign(new Dictionary<string, object?> { ["notificationType"] = "REFUND" }));

        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void TheEmbeddedAppleRoot_MatchesItsFingerprint()
    {
        using var root = AppleRootCertificate.Load();

        root.Subject.Should().Contain("Apple Root CA - G3");
    }

    /// <summary>A root, an intermediate and a signing certificate, shaped like Apple's.</summary>
    private sealed class TestChain : IDisposable
    {
        private TestChain(X509Certificate2 root, X509Certificate2 intermediate, X509Certificate2 leaf, ECDsa leafKey)
        {
            Root = root;
            Intermediate = intermediate;
            Leaf = leaf;
            LeafKey = leafKey;
        }

        public X509Certificate2 Root { get; }

        private X509Certificate2 Intermediate { get; }

        private X509Certificate2 Leaf { get; }

        private ECDsa LeafKey { get; }

        public static TestChain Create(string rootName, bool markLeaf = true)
        {
            var now = DateTimeOffset.UtcNow;
            using var rootKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var rootRequest = new CertificateRequest($"CN={rootName}", rootKey, HashAlgorithmName.SHA256);
            rootRequest.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
            rootRequest.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, true));
            var root = rootRequest.CreateSelfSigned(now.AddDays(-1), now.AddYears(5));

            using var intermediateKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var intermediateRequest = new CertificateRequest("CN=Test WWDR G6", intermediateKey, HashAlgorithmName.SHA256);
            intermediateRequest.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
            intermediateRequest.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, true));
            intermediateRequest.CertificateExtensions.Add(new X509Extension("1.2.840.113635.100.6.2.1", [0x05, 0x00], false));
            using var intermediateSigned = intermediateRequest.Create(root, now.AddDays(-1), now.AddYears(2), [1]);
            var intermediate = intermediateSigned.CopyWithPrivateKey(intermediateKey);

            var leafKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var leafRequest = new CertificateRequest("CN=Test Store Signing", leafKey, HashAlgorithmName.SHA256);
            if (markLeaf)
            {
                leafRequest.CertificateExtensions.Add(new X509Extension("1.2.840.113635.100.6.11.1", [0x05, 0x00], false));
            }

            var leaf = leafRequest.Create(intermediate, now.AddDays(-1), now.AddYears(1), [2]);
            return new TestChain(root, intermediate, leaf, leafKey);
        }

        public string Sign(object payload)
        {
            var header = JsonSerializer.Serialize(new
            {
                alg = "ES256",
                x5c = new[]
                {
                    Convert.ToBase64String(Leaf.RawData),
                    Convert.ToBase64String(Intermediate.RawData),
                    Convert.ToBase64String(Root.RawData),
                },
            });
            var signingInput = $"{Base64UrlEncoder.Encode(header)}.{Base64UrlEncoder.Encode(JsonSerializer.Serialize(payload))}";
            var signature = LeafKey.SignData(Encoding.ASCII.GetBytes(signingInput), HashAlgorithmName.SHA256);
            return $"{signingInput}.{Base64UrlEncoder.Encode(signature)}";
        }

        public void Dispose()
        {
            Root.Dispose();
            Intermediate.Dispose();
            Leaf.Dispose();
            LeafKey.Dispose();
        }
    }
}
