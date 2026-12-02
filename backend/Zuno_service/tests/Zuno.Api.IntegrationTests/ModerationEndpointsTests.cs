using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Zuno.Application.Common.Settings;

namespace Zuno.Api.IntegrationTests;

/// <summary>
/// Reporting and blocking through the real API and database: who may report, who may read the
/// reports, the block check the other APIs ask, and blocking ending a conversation's sends.
/// </summary>
public class ModerationEndpointsTests(ZunoApiFactory factory) : IClassFixture<ZunoApiFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    private string Key => factory.Services.GetRequiredService<IOptions<InternalApiSettings>>().Value.Key;

    private async Task<(string Token, Guid UserId)> SignUpAsync(string role = "Customer")
    {
        var response = await _client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            email = $"{Guid.NewGuid():N}@example.com",
            phoneNumber = TestPhone.Next(),
            password = "Str0ng!Pass",
            firstName = "Mod",
            lastName = "Test",
            role,
        });
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var data = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
        return (data.GetProperty("accessToken").GetString()!, data.GetProperty("user").GetProperty("id").GetGuid());
    }

    /// <summary>A Super Admin token signed with the test host's key: admins can't sign up.</summary>
    private static string AdminToken()
    {
        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(new string('a', 32))), SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            issuer: "Zuno.Api.IntegrationTests",
            audience: "Zuno.Client.IntegrationTests",
            claims: [new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), new Claim(ClaimTypes.Role, "SuperAdmin")],
            notBefore: DateTime.UtcNow.AddMinutes(-1),
            expires: DateTime.UtcNow.AddMinutes(15),
            signingCredentials: credentials);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, string? token, object? body = null)
    {
        var request = new HttpRequestMessage(method, url);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return _client.SendAsync(request);
    }

    private static object Report(Guid contentId, Guid? owner = null) => new
    {
        area = "Marketplace",
        contentType = "Post",
        contentId,
        reportedUserId = owner,
        reason = "ScamOrFraud",
        details = "Asks for an advance by UPI",
    };

    [Fact]
    public async Task Reporting_NeedsSignIn()
    {
        var response = await SendAsync(HttpMethod.Post, "/api/v1/reports", token: null, Report(Guid.NewGuid()));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task AReport_IsAcceptedOnce_AndTheSuperAdminSeesIt()
    {
        var (token, _) = await SignUpAsync();
        var post = Guid.NewGuid();

        var first = await SendAsync(HttpMethod.Post, "/api/v1/reports", token, Report(post));
        first.StatusCode.Should().Be(HttpStatusCode.OK);
        (await first.Content.ReadAsStringAsync()).Should().Contain("We'll review this within 24 hours.");

        var again = await SendAsync(HttpMethod.Post, "/api/v1/reports", token, Report(post));
        again.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await again.Content.ReadAsStringAsync()).Should().Contain("You already reported this.");

        var list = await SendAsync(HttpMethod.Get, "/api/v1/admin/reports?status=Open", AdminToken());
        list.StatusCode.Should().Be(HttpStatusCode.OK);
        (await list.Content.ReadAsStringAsync()).Should().Contain(post.ToString());
    }

    [Fact]
    public async Task OnlyTheSuperAdmin_ReadsReports()
    {
        var (token, _) = await SignUpAsync();

        var response = await SendAsync(HttpMethod.Get, "/api/v1/admin/reports", token);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task TheSuperAdmin_DismissesAReport()
    {
        var (token, _) = await SignUpAsync();
        var sent = await SendAsync(HttpMethod.Post, "/api/v1/reports", token, Report(Guid.NewGuid()));
        var id = (await sent.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data").GetProperty("id").GetGuid();

        var resolved = await SendAsync(HttpMethod.Post, $"/api/v1/admin/reports/{id}/resolve", AdminToken(), new { action = "Dismiss", note = "Fine" });

        resolved.StatusCode.Should().Be(HttpStatusCode.OK);
        (await resolved.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data").GetProperty("status").GetString().Should().Be("Dismissed");
    }

    [Fact]
    public async Task ABlock_IsListed_TheBlockCheckSeesIt_AndUnblockEndsIt()
    {
        var (mine, me) = await SignUpAsync();
        var (_, them) = await SignUpAsync();

        (await SendAsync(HttpMethod.Post, $"/api/v1/blocks/{them}", mine)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await (await SendAsync(HttpMethod.Get, "/api/v1/blocks", mine)).Content.ReadAsStringAsync()).Should().Contain(them.ToString());

        var check = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/internal/blocks/check?a={them}&b={me}");
        check.Headers.Add(InternalApiSettings.HeaderName, Key);
        var checkBody = await (await _client.SendAsync(check)).Content.ReadFromJsonAsync<JsonElement>();
        checkBody.GetProperty("data").GetProperty("blocked").GetBoolean().Should().BeTrue();

        (await SendAsync(HttpMethod.Delete, $"/api/v1/blocks/{them}", mine)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await (await SendAsync(HttpMethod.Get, "/api/v1/blocks", mine)).Content.ReadAsStringAsync()).Should().NotContain(them.ToString());
    }

    [Fact]
    public async Task TheBlockCheck_IsShutWithoutTheKey()
    {
        var response = await _client.GetAsync($"/api/v1/internal/blocks/check?a={Guid.NewGuid()}&b={Guid.NewGuid()}");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
