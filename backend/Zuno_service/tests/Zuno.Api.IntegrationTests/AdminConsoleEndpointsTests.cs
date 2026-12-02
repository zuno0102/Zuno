using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.IdentityModel.Tokens;

namespace Zuno.Api.IntegrationTests;

/// <summary>
/// The Super Admin console through the real API and database: only the Super Admin reads it, the
/// starting banner settings are there, and renewals move on when marked renewed.
/// </summary>
public class AdminConsoleEndpointsTests(ZunoApiFactory factory) : IClassFixture<ZunoApiFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    private static string Token(string role)
    {
        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(new string('a', 32))), SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            issuer: "Zuno.Api.IntegrationTests",
            audience: "Zuno.Client.IntegrationTests",
            claims: [new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), new Claim(ClaimTypes.Role, role)],
            notBefore: DateTime.UtcNow.AddMinutes(-1),
            expires: DateTime.UtcNow.AddMinutes(15),
            signingCredentials: credentials);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, string role, object? body = null)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token(role));
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return _client.SendAsync(request);
    }

    private static async Task<JsonElement> DataAsync(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
    }

    [Theory]
    [InlineData("/api/v1/admin/overview")]
    [InlineData("/api/v1/admin/revenue?period=month")]
    [InlineData("/api/v1/admin/revenue/monthly?months=6")]
    [InlineData("/api/v1/admin/renewals")]
    [InlineData("/api/v1/admin/banner-settings")]
    public async Task OnlyTheSuperAdmin_ReadsTheConsole(string url)
    {
        (await SendAsync(HttpMethod.Get, url, "BusinessOwner")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await SendAsync(HttpMethod.Get, url, "SuperAdmin")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Overview_And_Revenue_HaveTheirShape()
    {
        var overview = await DataAsync(await SendAsync(HttpMethod.Get, "/api/v1/admin/overview", "SuperAdmin"));
        overview.GetProperty("businesses").GetProperty("total").GetInt32().Should().BeGreaterThanOrEqualTo(0);
        overview.GetProperty("attention").GetProperty("renewalsDue").ValueKind.Should().Be(JsonValueKind.Array);

        var revenue = await DataAsync(await SendAsync(HttpMethod.Get, "/api/v1/admin/revenue?period=year", "SuperAdmin"));
        revenue.GetProperty("rows").GetArrayLength().Should().Be(7);
        revenue.GetProperty("total").GetProperty("type").GetString().Should().Be("Total");

        (await SendAsync(HttpMethod.Get, "/api/v1/admin/revenue?period=week", "SuperAdmin")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task BannerSettings_StartWithTheFourPlansAndRules_AndABusinessSeesThem()
    {
        var settings = await DataAsync(await SendAsync(HttpMethod.Get, "/api/v1/admin/banner-settings", "SuperAdmin"));
        settings.GetProperty("plans").GetArrayLength().Should().BeGreaterThanOrEqualTo(4);
        settings.GetProperty("rules").GetProperty("width").GetInt32().Should().BeGreaterThan(0);

        var forBusiness = await DataAsync(await SendAsync(HttpMethod.Get, "/api/v1/business/banner-settings", "BusinessOwner"));
        forBusiness.GetProperty("plans").EnumerateArray().Should().OnlyContain(p => p.GetProperty("isActive").GetBoolean());
    }

    [Fact]
    public async Task BannerSettings_RefuseAFileLimitOutOfRange()
    {
        var response = await SendAsync(HttpMethod.Put, "/api/v1/admin/banner-settings", "SuperAdmin", new
        {
            plans = Array.Empty<object>(),
            rules = new { width = 1200, height = 400, maxKb = 999999, allowedTypes = new[] { "jpg" }, allowCrop = true, reviewBeforeShowing = true, maxLivePerArea = 5 },
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ARenewal_IsAdded_MarkedRenewed_AndMovesOnAYear()
    {
        var created = await DataAsync(await SendAsync(HttpMethod.Post, "/api/v1/admin/renewals", "SuperAdmin", new
        {
            name = $"Domain {Guid.NewGuid():N}",
            renewsOn = "2026-12-14",
            repeat = "Yearly",
            cost = "₹899",
            url = "https://example.com/billing",
        }));
        var id = created.GetProperty("id").GetGuid();

        var renewed = await DataAsync(await SendAsync(HttpMethod.Post, $"/api/v1/admin/renewals/{id}/renewed", "SuperAdmin"));

        renewed.GetProperty("renewsOn").GetString().Should().Be("2027-12-14");
        (await SendAsync(HttpMethod.Delete, $"/api/v1/admin/renewals/{id}", "SuperAdmin")).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task BusinessList_TakesTheNewFiltersAndSearch()
    {
        foreach (var status in new[] { "active", "inactive", "paid", "free", "all", "Pending" })
        {
            var rows = await DataAsync(await SendAsync(HttpMethod.Get, $"/api/v1/admin/businesses?status={status}&search=zz-no-match", "SuperAdmin"));
            rows.GetArrayLength().Should().Be(0);
        }
    }
}
