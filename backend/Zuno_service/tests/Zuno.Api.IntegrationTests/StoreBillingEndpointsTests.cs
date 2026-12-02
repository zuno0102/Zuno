using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using MediatR;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Zuno.Application.Common.Interfaces;
using Zuno.Application.Modules.BusinessPlans;
using Zuno.Domain.Exceptions;

namespace Zuno.Api.IntegrationTests;

/// <summary>A host whose store checkers are stand-ins, so no real store is called.</summary>
public class StoreBillingApiFactory : ZunoApiFactory
{
    public FakeGoogle Google { get; } = new();

    public FakeApple Apple { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IGooglePlayReceipts>();
            services.RemoveAll<IAppStoreReceipts>();
            services.AddSingleton<IGooglePlayReceipts>(Google);
            services.AddSingleton<IAppStoreReceipts>(Apple);
        });
    }

    /// <summary>Google: each token stands for a paid purchase of the product it names (<c>product|order</c>).</summary>
    public sealed class FakeGoogle : IGooglePlayReceipts
    {
        public List<string> Consumed { get; } = [];

        public List<VoidedPurchase> Voided { get; } = [];

        public bool IsConfigured => true;

        public Task<StoreReceipt> VerifyAsync(string productId, string purchaseToken, CancellationToken cancellationToken)
        {
            var parts = purchaseToken.Split('|');
            return Task.FromResult(new StoreReceipt(parts[1], parts[0], DateTimeOffset.UtcNow));
        }

        public Task ConsumeAsync(string productId, string purchaseToken, CancellationToken cancellationToken)
        {
            Consumed.Add(purchaseToken);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<VoidedPurchase>> VoidedSinceAsync(DateTimeOffset since, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<VoidedPurchase>>(Voided.ToList());
    }

    /// <summary>Apple: the "signed transaction" is <c>product|transaction</c>; a notification is <c>TYPE|transaction</c>.</summary>
    public sealed class FakeApple : IAppStoreReceipts
    {
        public bool IsConfigured => true;

        public StoreReceipt Verify(string signedTransaction)
        {
            var parts = signedTransaction.Split('|');
            return new StoreReceipt(parts[1], parts[0], DateTimeOffset.UtcNow);
        }

        public AppStoreNotification ReadNotification(string signedPayload)
        {
            var parts = signedPayload.Split('|');
            if (parts[0] == "FORGED")
            {
                throw new DomainException("We couldn't confirm this purchase with the App Store. You won't be charged twice; try again.");
            }

            return new AppStoreNotification(parts[0], null, new StoreReceipt(parts[1], "zuno.plan.all3_monthly", DateTimeOffset.UtcNow), DateTimeOffset.UtcNow);
        }
    }
}

/// <summary>
/// Plans and hiring-post fees bought in the apps: the store receipt runs the plan once, a receipt can
/// pay only once, a product must match what is bought, and a store refund takes the days back.
/// </summary>
public class StoreBillingEndpointsTests(StoreBillingApiFactory factory) : IClassFixture<StoreBillingApiFactory>
{
    private const string AllThreeMonthly = "c6666666-0000-0000-0000-000000000014";
    private const string AllThreeProduct = "zuno.plan.all3_monthly";
    private const string HiringMonth = "c5555555-0000-0000-0000-000000000001";

    private readonly HttpClient _client = factory.CreateClient();

    private static async Task<JsonElement> DataAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        response.IsSuccessStatusCode.Should().BeTrue(text);
        return JsonDocument.Parse(text).RootElement.GetProperty("data");
    }

    private async Task<string> BusinessAsync()
    {
        var registered = await _client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            email = $"{Guid.NewGuid():N}@example.com",
            phoneNumber = TestPhone.Next(),
            password = "Str0ng!Pass",
            firstName = "Asha",
            lastName = "Rao",
            role = "BusinessOwner",
        });
        return (await DataAsync(registered)).GetProperty("accessToken").GetString()!;
    }

    private Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, string? token, object? body = null)
    {
        var request = new HttpRequestMessage(method, url);
        if (token is not null)
        {
            request.Headers.Add("Authorization", $"Bearer {token}");
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return _client.SendAsync(request);
    }

    private Task<HttpResponseMessage> BuyAsync(string token, string channel, string product, string receipt) =>
        SendAsync(HttpMethod.Post, "/api/v1/business/plan/purchase/store", token,
            new { planId = AllThreeMonthly, channel, productId = product, token = receipt });

    [Fact]
    public async Task ThePlanOffers_CarryTheirStoreProducts()
    {
        var token = await BusinessAsync();

        var plan = await DataAsync(await SendAsync(HttpMethod.Get, "/api/v1/business/plan", token));

        var all3 = plan.GetProperty("plans").EnumerateArray().Single(p => p.GetProperty("id").GetString() == AllThreeMonthly);
        all3.GetProperty("playProductId").GetString().Should().Be(AllThreeProduct);
        all3.GetProperty("appStoreProductId").GetString().Should().Be(AllThreeProduct);
        plan.GetProperty("googlePlayBilling").GetBoolean().Should().BeTrue();
    }

    [Theory]
    [InlineData("GooglePlay")]
    [InlineData("AppStore")]
    public async Task AStoreReceipt_RunsThePlanFor30Days(string channel)
    {
        var token = await BusinessAsync();
        var receipt = $"{AllThreeProduct}|{channel}-{Guid.NewGuid():N}";

        var plan = await DataAsync(await BuyAsync(token, channel, AllThreeProduct, receipt));

        plan.GetProperty("isBasic").GetBoolean().Should().BeFalse();
        plan.GetProperty("includesMarketplace").GetBoolean().Should().BeTrue();
        var ends = plan.GetProperty("endsAt").GetDateTimeOffset();
        ends.Should().BeCloseTo(DateTimeOffset.UtcNow.AddDays(30), TimeSpan.FromMinutes(5));
        if (channel == "GooglePlay")
        {
            factory.Google.Consumed.Should().Contain(receipt, "a Google purchase is consumed so it can be bought again");
        }
    }

    [Fact]
    public async Task TheSameReceiptSentTwice_PaysOnce()
    {
        var token = await BusinessAsync();
        var receipt = $"{AllThreeProduct}|GPA.{Guid.NewGuid():N}";

        var first = await DataAsync(await BuyAsync(token, "GooglePlay", AllThreeProduct, receipt));
        var again = await DataAsync(await BuyAsync(token, "GooglePlay", AllThreeProduct, receipt));

        again.GetProperty("endsAt").GetDateTimeOffset().Should().Be(first.GetProperty("endsAt").GetDateTimeOffset());
    }

    [Fact]
    public async Task AReceiptAnotherBusinessUsed_IsRefused()
    {
        var receipt = $"{AllThreeProduct}|GPA.{Guid.NewGuid():N}";
        await DataAsync(await BuyAsync(await BusinessAsync(), "GooglePlay", AllThreeProduct, receipt));

        var stolen = await BuyAsync(await BusinessAsync(), "GooglePlay", AllThreeProduct, receipt);

        stolen.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await stolen.Content.ReadAsStringAsync()).Should().Contain(StorePurchaseRules.Used);
    }

    [Fact]
    public async Task AReceiptForAnotherProduct_IsRefused()
    {
        var token = await BusinessAsync();

        // The app says All 3, but the store's record is for the cheaper Service plan.
        var response = await BuyAsync(token, "AppStore", AllThreeProduct, $"zuno.plan.service_monthly|{Guid.NewGuid():N}");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Contain(StorePurchaseRules.NotSold);
    }

    [Fact]
    public async Task AnAppleRefund_TakesTheDaysBack_AndTwiceActsOnce()
    {
        var token = await BusinessAsync();
        var transaction = Guid.NewGuid().ToString("N");
        await DataAsync(await BuyAsync(token, "AppStore", AllThreeProduct, $"{AllThreeProduct}|{transaction}"));

        (await SendAsync(HttpMethod.Post, "/api/v1/stores/apple/notifications", null, new { signedPayload = $"REFUND|{transaction}" }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await SendAsync(HttpMethod.Post, "/api/v1/stores/apple/notifications", null, new { signedPayload = $"REFUND|{transaction}" }))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        var plan = await DataAsync(await SendAsync(HttpMethod.Get, "/api/v1/business/plan", token));
        plan.GetProperty("isBasic").GetBoolean().Should().BeTrue("the refunded plan ended at once");
    }

    [Fact]
    public async Task AnAppleNotification_ForAnUnknownTransaction_IsAcceptedAndIgnored() =>
        (await SendAsync(HttpMethod.Post, "/api/v1/stores/apple/notifications", null, new { signedPayload = $"REFUND|{Guid.NewGuid():N}" }))
            .StatusCode.Should().Be(HttpStatusCode.OK);

    [Fact]
    public async Task AForgedAppleNotification_IsRefused() =>
        (await SendAsync(HttpMethod.Post, "/api/v1/stores/apple/notifications", null, new { signedPayload = "FORGED|x" }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

    [Fact]
    public async Task AGoogleRefund_FoundByTheDailyCheck_TakesTheDaysBack()
    {
        var token = await BusinessAsync();
        var receipt = $"{AllThreeProduct}|GPA.{Guid.NewGuid():N}";
        await DataAsync(await BuyAsync(token, "GooglePlay", AllThreeProduct, receipt));
        factory.Google.Voided.Add(new VoidedPurchase(receipt, null, DateTimeOffset.UtcNow));

        using (var scope = factory.Services.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<ISender>();
            (await sender.Send(new CheckGooglePlayRefundsCommand())).Should().BeGreaterThan(0);
        }

        var plan = await DataAsync(await SendAsync(HttpMethod.Get, "/api/v1/business/plan", token));
        plan.GetProperty("isBasic").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task AHiringFeeBoughtInTheApp_PutsTheVacancyLive()
    {
        var token = await BusinessAsync();
        var vacancy = await DataAsync(await SendAsync(HttpMethod.Post, "/api/v1/business/vacancies", token, new
        {
            title = "Store helper",
            jobTypeId = "c3333333-0000-0000-0000-000000000001",
            openings = 1,
            salaryMin = 12000,
            payPeriod = "PerMonth",
            workingDaysPerWeek = 6,
            requirements = Array.Empty<object>(),
        }));
        var id = vacancy.GetProperty("id").GetString();

        var paid = await DataAsync(await SendAsync(HttpMethod.Post, $"/api/v1/business/vacancies/{id}/payment/store", token, new
        {
            feePlanId = HiringMonth,
            channel = "GooglePlay",
            productId = "zuno.hiring.30d",
            token = $"zuno.hiring.30d|GPA.{Guid.NewGuid():N}",
        }));

        paid.GetProperty("expiresAt").GetDateTimeOffset().Should().BeCloseTo(DateTimeOffset.UtcNow.AddDays(30), TimeSpan.FromMinutes(5));
    }

    [Fact]
    public async Task StoreBuying_NeedsABusinessSignIn() =>
        (await BuyAsync(null!, "GooglePlay", AllThreeProduct, "x|y")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
}
