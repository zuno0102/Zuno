using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Zuno.Application.Common.Settings;
using Zuno.Domain.Exceptions;
using Zuno.Infrastructure.StoreBilling;

namespace Zuno.Infrastructure.UnitTests.StoreBilling;

/// <summary>
/// Google Play purchases: signing in as the service account, reading a purchase's state, consuming
/// it, and listing refunds, against a stand-in for Google.
/// </summary>
public class GooglePlayReceiptsTests
{
    private const string Product = "zuno.plan.all3_monthly";
    private const string Token = "purchase-token-123";

    private readonly FakeGoogle _google = new();

    private GooglePlayReceipts Receipts() => new(
        new HttpClient(_google),
        Options.Create(new StoreBillingSettings
        {
            GooglePlay = new GooglePlayBillingSettings { PackageName = "com.zuno.zuno", ServiceAccountJson = ServiceAccount() },
        }),
        TimeProvider.System,
        NullLogger<GooglePlayReceipts>.Instance);

    private static string ServiceAccount()
    {
        using var rsa = RSA.Create(2048);
        return JsonSerializer.Serialize(new
        {
            client_email = "zuno-billing@example.iam.gserviceaccount.com",
            private_key = rsa.ExportPkcs8PrivateKeyPem(),
            private_key_id = "key-1",
            token_uri = "https://oauth2.example/token",
        });
    }

    [Fact]
    public async Task APaidPurchase_GivesTheOrderIdAndProduct()
    {
        _google.Purchase = """{"purchaseState":0,"orderId":"GPA.1234-5678","productId":"zuno.plan.all3_monthly","purchaseTimeMillis":"1764600000000"}""";

        var receipt = await Receipts().VerifyAsync(Product, Token, CancellationToken.None);

        receipt.TransactionId.Should().Be("GPA.1234-5678");
        receipt.ProductId.Should().Be(Product);
        receipt.PurchasedAt.Should().Be(DateTimeOffset.FromUnixTimeMilliseconds(1764600000000));
        _google.Requests.Should().Contain(r => r.StartsWith("GET https://androidpublisher.googleapis.com/androidpublisher/v3/applications/com.zuno.zuno/purchases/products/zuno.plan.all3_monthly/tokens/purchase-token-123"));
        _google.Authorizations.Should().OnlyContain(a => a == "Bearer access-1");
    }

    [Fact]
    public async Task SigningIn_SendsASignedJwtForThePlayScope()
    {
        _google.Purchase = """{"purchaseState":0,"orderId":"GPA.1"}""";

        await Receipts().VerifyAsync(Product, Token, CancellationToken.None);

        _google.TokenForm.Should().Contain("grant_type=urn%3Aietf%3Aparams%3Aoauth%3Agrant-type%3Ajwt-bearer");
        var assertion = Uri.UnescapeDataString(_google.TokenForm!.Split("assertion=")[1]);
        var claims = JsonDocument.Parse(Microsoft.IdentityModel.Tokens.Base64UrlEncoder.Decode(assertion.Split('.')[1])).RootElement;
        claims.GetProperty("scope").GetString().Should().Be(GooglePlayReceipts.Scope);
        claims.GetProperty("iss").GetString().Should().Be("zuno-billing@example.iam.gserviceaccount.com");
        claims.GetProperty("aud").GetString().Should().Be("https://oauth2.example/token");
    }

    [Fact]
    public async Task TheAccessToken_IsKeptBetweenCalls()
    {
        _google.Purchase = """{"purchaseState":0,"orderId":"GPA.1"}""";
        var receipts = Receipts();

        await receipts.VerifyAsync(Product, Token, CancellationToken.None);
        await receipts.ConsumeAsync(Product, Token, CancellationToken.None);

        _google.TokenCalls.Should().Be(1);
    }

    [Theory]
    [InlineData(2, GooglePlayReceipts.Pending)]
    [InlineData(1, GooglePlayReceipts.Cancelled)]
    public async Task ANotPaidPurchase_IsRefused(int state, string message)
    {
        _google.Purchase = $$"""{"purchaseState":{{state}},"orderId":"GPA.1"}""";

        var act = () => Receipts().VerifyAsync(Product, Token, CancellationToken.None);

        await act.Should().ThrowAsync<DomainException>().WithMessage(message);
    }

    [Fact]
    public async Task AnUnknownToken_IsRefused()
    {
        _google.PurchaseStatus = HttpStatusCode.NotFound;

        var act = () => Receipts().VerifyAsync(Product, Token, CancellationToken.None);

        await act.Should().ThrowAsync<DomainException>().WithMessage(GooglePlayReceipts.NotFound);
    }

    [Fact]
    public async Task AGoogleError_SaysTryAgain()
    {
        _google.PurchaseStatus = HttpStatusCode.InternalServerError;

        var act = () => Receipts().VerifyAsync(Product, Token, CancellationToken.None);

        await act.Should().ThrowAsync<DomainException>().WithMessage(GooglePlayReceipts.CouldNotCheck);
    }

    [Fact]
    public async Task Consume_PostsToThePurchasesConsume()
    {
        await Receipts().ConsumeAsync(Product, Token, CancellationToken.None);

        _google.Requests.Should().Contain("POST https://androidpublisher.googleapis.com/androidpublisher/v3/applications/com.zuno.zuno/purchases/products/zuno.plan.all3_monthly/tokens/purchase-token-123:consume");
    }

    [Fact]
    public async Task Refunds_AreReadAcrossPages()
    {
        _google.VoidedPages.Enqueue("""{"voidedPurchases":[{"purchaseToken":"t1","orderId":"GPA.1","voidedTimeMillis":"1764700000000"}],"tokenPagination":{"nextPageToken":"p2"}}""");
        _google.VoidedPages.Enqueue("""{"voidedPurchases":[{"purchaseToken":"t2","voidedTimeMillis":"1764710000000"}]}""");

        var voided = await Receipts().VoidedSinceAsync(DateTimeOffset.FromUnixTimeMilliseconds(1764000000000), CancellationToken.None);

        voided.Select(v => v.PurchaseToken).Should().Equal("t1", "t2");
        voided[0].OrderId.Should().Be("GPA.1");
        voided[1].OrderId.Should().BeNull();
        _google.Requests.Should().Contain(r => r.Contains("voidedpurchases?startTime=1764000000000") && r.Contains("&token=p2"));
    }

    private sealed class FakeGoogle : HttpMessageHandler
    {
        public string Purchase { get; set; } = "{}";

        public HttpStatusCode PurchaseStatus { get; set; } = HttpStatusCode.OK;

        public Queue<string> VoidedPages { get; } = new();

        public List<string> Requests { get; } = [];

        public List<string> Authorizations { get; } = [];

        public string? TokenForm { get; private set; }

        public int TokenCalls { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.ToString();
            if (url == "https://oauth2.example/token")
            {
                TokenCalls++;
                TokenForm = await request.Content!.ReadAsStringAsync(cancellationToken);
                return Json("""{"access_token":"access-1","expires_in":3600}""");
            }

            Requests.Add($"{request.Method} {url}");
            Authorizations.Add(request.Headers.Authorization?.ToString() ?? string.Empty);
            if (url.Contains("voidedpurchases"))
            {
                return Json(VoidedPages.Count > 0 ? VoidedPages.Dequeue() : "{}");
            }

            return url.EndsWith(":consume")
                ? new HttpResponseMessage(HttpStatusCode.NoContent)
                : new HttpResponseMessage(PurchaseStatus) { Content = new StringContent(Purchase) };
        }

        private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body) };
    }
}
