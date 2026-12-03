using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Zuno.Application.Common.Security;
using Zuno.Application.Common.Settings;
using Zuno.Domain.Entities;
using Zuno.Infrastructure.Persistence;

namespace Zuno.Api.IntegrationTests;

/// <summary>
/// The Super Admin's two-step sign-in and the admin action log, through the real API and database:
/// a password alone gives no tokens, the app code does, and every admin change is written down.
/// </summary>
public class AdminSecurityEndpointsTests(ZunoApiFactory factory) : IClassFixture<ZunoApiFactory>
{
    private const string Password = "Str0ng!Pass";

    private readonly HttpClient _client = factory.CreateClient();

    private static async Task<JsonElement> DataAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");

    private static async Task<string> MessageAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("message").GetString() ?? string.Empty;

    /// <summary>A new account made a Super Admin in the database, as the seed does.</summary>
    internal static async Task<(Guid Id, string Email)> NewSuperAdminAsync(ZunoApiFactory factory, HttpClient client)
    {
        var email = $"{Guid.NewGuid():N}@example.com";
        var registered = await client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            email,
            phoneNumber = TestPhone.Next(),
            password = Password,
            firstName = "Asha",
            lastName = "Admin",
            role = "Customer",
        });
        registered.StatusCode.Should().Be(HttpStatusCode.OK);
        var id = (await DataAsync(registered)).GetProperty("user").GetProperty("id").GetGuid();

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ZunoDbContext>();
        var role = await db.Roles.SingleAsync(r => r.Name == "SuperAdmin");
        var user = await db.Users.SingleAsync(u => u.Id == id);
        user.RoleId = role.Id;
        await db.SaveChangesAsync();
        return (id, email);
    }

    private Task<HttpResponseMessage> LoginAsync(string email, string password = Password) =>
        _client.PostAsJsonAsync("/api/v1/auth/login", new { emailOrPhone = email, password });

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, string? token, object? body = null)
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

        return await _client.SendAsync(request);
    }

    private static string CodeFor(string secret, int stepsAhead = 0) =>
        Totp.Code(Base32.Decode(secret), Totp.StepAt(DateTimeOffset.UtcNow) + stepsAhead);

    private async Task<List<AdminAction>> ActionsAsync(Func<AdminAction, bool> which)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ZunoDbContext>();
        return (await db.AdminActions.AsNoTracking().ToListAsync()).Where(which).ToList();
    }

    /// <summary>A Super Admin with two-step sign-in set up, signed in: the access token and the secret.</summary>
    private async Task<(Guid Id, string Email, string Token, string Secret, List<string> Codes)> SignedInSuperAdminAsync()
    {
        var (id, email) = await NewSuperAdminAsync(factory, _client);
        var start = await DataAsync(await LoginAsync(email));
        var secret = start.GetProperty("twoFactorSecret").GetString()!;
        var setup = await _client.PostAsJsonAsync("/api/v1/auth/login/two-factor/setup", new
        {
            challengeToken = start.GetProperty("challengeToken").GetString(),
            code = CodeFor(secret),
        });
        setup.StatusCode.Should().Be(HttpStatusCode.OK);
        var auth = await DataAsync(setup);
        var codes = auth.GetProperty("recoveryCodes").EnumerateArray().Select(c => c.GetString()!).ToList();
        return (id, email, auth.GetProperty("accessToken").GetString()!, secret, codes);
    }

    [Fact]
    public async Task Password_then_setup_then_code_gives_tokens_only_at_the_end()
    {
        var (id, email) = await NewSuperAdminAsync(factory, _client);

        // 1. Right password, first time: a setup ticket and the secret, no tokens.
        var first = await LoginAsync(email);
        first.StatusCode.Should().Be(HttpStatusCode.OK);
        var start = await DataAsync(first);
        start.GetProperty("requiresTwoFactorSetup").GetBoolean().Should().BeTrue();
        start.GetProperty("accessToken").GetString().Should().BeEmpty();
        start.GetProperty("refreshToken").GetString().Should().BeEmpty();
        var secret = start.GetProperty("twoFactorSecret").GetString()!;
        start.GetProperty("otpauthUri").GetString().Should().StartWith("otpauth://totp/").And.Contain(secret.Replace(" ", string.Empty));

        // 2. The code the app makes from that secret turns it on: tokens and 10 backup codes, once.
        var setup = await _client.PostAsJsonAsync("/api/v1/auth/login/two-factor/setup", new
        {
            challengeToken = start.GetProperty("challengeToken").GetString(),
            code = CodeFor(secret),
        });
        setup.StatusCode.Should().Be(HttpStatusCode.OK);
        var auth = await DataAsync(setup);
        auth.GetProperty("accessToken").GetString().Should().NotBeNullOrEmpty();
        auth.GetProperty("recoveryCodes").GetArrayLength().Should().Be(10);

        // 3. The setup ticket cannot be used again.
        var replay = await _client.PostAsJsonAsync("/api/v1/auth/login/two-factor/setup", new
        {
            challengeToken = start.GetProperty("challengeToken").GetString(),
            code = CodeFor(secret, 1),
        });
        replay.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // 4. Next sign-in: a code ticket, then the code gives tokens. The step after the one used at
        //    setup, since a code is never taken twice.
        var again = await DataAsync(await LoginAsync(email));
        again.GetProperty("requiresTwoFactor").GetBoolean().Should().BeTrue();
        again.GetProperty("twoFactorSecret").ValueKind.Should().BeOneOf(JsonValueKind.Null, JsonValueKind.Undefined);
        var ticket = again.GetProperty("challengeToken").GetString();

        var wrong = await _client.PostAsJsonAsync("/api/v1/auth/login/two-factor", new { challengeToken = ticket, code = "000000" });
        wrong.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await MessageAsync(wrong)).Should().Be("That code is wrong. Check the time on your phone and try again.");

        var signedIn = await _client.PostAsJsonAsync("/api/v1/auth/login/two-factor", new { challengeToken = ticket, code = CodeFor(secret, 1) });
        signedIn.StatusCode.Should().Be(HttpStatusCode.OK);
        var token = (await DataAsync(signedIn)).GetProperty("accessToken").GetString();

        // The tokens are real: the admin console opens.
        (await SendAsync(HttpMethod.Get, "/api/v1/admin/overview", token)).StatusCode.Should().Be(HttpStatusCode.OK);
        var status = await DataAsync(await SendAsync(HttpMethod.Get, "/api/v1/auth/me/two-factor", token));
        status.GetProperty("enabled").GetBoolean().Should().BeTrue();
        status.GetProperty("recoveryCodesLeft").GetInt32().Should().Be(10);

        // 5. The same ticket is spent.
        var spent = await _client.PostAsJsonAsync("/api/v1/auth/login/two-factor", new { challengeToken = ticket, code = CodeFor(secret, -1) });
        spent.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // Every step is in the log.
        (await ActionsAsync(a => a.AdminUserId == id)).Select(a => a.Action).Should().Contain(
        [
            "Set up two-step sign-in and signed in",
            "Sign-in failed: wrong code",
            "Signed in",
        ]);
    }

    [Fact]
    public async Task A_backup_code_works_once()
    {
        var admin = await SignedInSuperAdminAsync();

        async Task<HttpResponseMessage> WithBackupCode(string code)
        {
            var ticket = (await DataAsync(await LoginAsync(admin.Email))).GetProperty("challengeToken").GetString();
            return await _client.PostAsJsonAsync("/api/v1/auth/login/two-factor", new { challengeToken = ticket, recoveryCode = code });
        }

        (await WithBackupCode(admin.Codes[0])).StatusCode.Should().Be(HttpStatusCode.OK);
        var reused = await WithBackupCode(admin.Codes[0]);
        reused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await MessageAsync(reused)).Should().Be("That backup code is wrong or already used.");

        var status = await DataAsync(await SendAsync(HttpMethod.Get, "/api/v1/auth/me/two-factor", admin.Token));
        status.GetProperty("recoveryCodesLeft").GetInt32().Should().Be(9);
    }

    [Fact]
    public async Task New_backup_codes_need_a_current_code()
    {
        var admin = await SignedInSuperAdminAsync();

        (await SendAsync(HttpMethod.Post, "/api/v1/auth/me/two-factor/recovery-codes", admin.Token, new { code = "000000" }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var made = await SendAsync(HttpMethod.Post, "/api/v1/auth/me/two-factor/recovery-codes", admin.Token, new { code = CodeFor(admin.Secret, 1) });
        made.StatusCode.Should().Be(HttpStatusCode.OK);
        var fresh = (await DataAsync(made)).EnumerateArray().Select(c => c.GetString()).ToList();
        fresh.Should().HaveCount(10).And.NotIntersectWith(admin.Codes);
    }

    [Fact]
    public async Task Three_wrong_passwords_lock_a_Super_Admin_and_say_until_when()
    {
        var (id, email) = await NewSuperAdminAsync(factory, _client);

        for (var i = 0; i < 3; i++)
        {
            (await LoginAsync(email, "Wrong!Pass1")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }

        var locked = await LoginAsync(email);
        locked.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await MessageAsync(locked)).Should().MatchRegex(@"^Too many tries\. Try again after \d{1,2}:\d{2} (AM|PM)\.$");

        (await ActionsAsync(a => a.AdminUserId == id)).Select(a => a.Action).Should().Equal(
            "Sign-in failed: wrong password", "Sign-in failed: wrong password", "Sign-in failed: locked for 30 minutes");
    }

    [Fact]
    public async Task Three_wrong_passwords_do_not_lock_anyone_else()
    {
        var email = $"{Guid.NewGuid():N}@example.com";
        (await _client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            email, phoneNumber = TestPhone.Next(), password = Password, firstName = "Ravi", lastName = "Kumar", role = "Customer",
        })).StatusCode.Should().Be(HttpStatusCode.OK);

        for (var i = 0; i < 3; i++)
        {
            (await LoginAsync(email, "Wrong!Pass1")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }

        var signedIn = await LoginAsync(email);
        signedIn.StatusCode.Should().Be(HttpStatusCode.OK);
        (await DataAsync(signedIn)).GetProperty("accessToken").GetString().Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task An_admin_change_is_logged_with_its_label_and_a_read_is_not()
    {
        var admin = await SignedInSuperAdminAsync();
        var owner = await _client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            email = $"{Guid.NewGuid():N}@example.com", phoneNumber = TestPhone.Next(), password = Password,
            firstName = "Meera", lastName = "Stores", role = "BusinessOwner",
        });
        var ownerId = (await DataAsync(owner)).GetProperty("user").GetProperty("id").GetGuid();
        Guid profileId;
        using (var scope = factory.Services.CreateScope())
        {
            profileId = await scope.ServiceProvider.GetRequiredService<ZunoDbContext>().BusinessOwnerProfiles
                .Where(p => p.UserId == ownerId).Select(p => p.Id).SingleAsync();
        }

        var before = (await ActionsAsync(a => a.AdminUserId == admin.Id)).Count;
        (await SendAsync(HttpMethod.Get, "/api/v1/admin/overview", admin.Token)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await SendAsync(HttpMethod.Get, "/api/v1/admin/actions", admin.Token)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ActionsAsync(a => a.AdminUserId == admin.Id)).Should().HaveCount(before, "reading is not logged");

        // Rejecting is always allowed (approving needs a complete business).
        (await SendAsync(HttpMethod.Post, $"/api/v1/admin/businesses/{profileId}/reject", admin.Token))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        var row = (await ActionsAsync(a => a.AdminUserId == admin.Id && a.Target == profileId.ToString())).Should().ContainSingle().Subject;
        row.Action.Should().Be("Rejected business");
        row.Area.Should().Be("Service");
        row.Method.Should().Be("POST");
        row.StatusCode.Should().Be(200);
        row.AdminName.Should().Be($"Asha Admin · {admin.Email}");

        // And the Super Admin reads it back, searchable.
        var list = await DataAsync(await SendAsync(HttpMethod.Get, $"/api/v1/admin/actions?search={profileId}", admin.Token));
        list.GetArrayLength().Should().Be(1);
        list[0].GetProperty("action").GetString().Should().Be("Rejected business");
        list[0].GetProperty("result").GetString().Should().Be("Done");
    }

    [Fact]
    public async Task A_change_refused_to_someone_who_is_not_a_Super_Admin_is_logged_as_refused()
    {
        var who = Guid.NewGuid();
        var settings = factory.Services.GetRequiredService<IOptions<JwtSettings>>().Value;
        var token = new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(
            settings.Issuer, settings.Audience,
            [new Claim(ClaimTypes.NameIdentifier, who.ToString()), new Claim(ClaimTypes.Role, "Customer")],
            expires: DateTime.UtcNow.AddMinutes(5),
            signingCredentials: new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.SigningKey)), SecurityAlgorithms.HmacSha256)));

        (await SendAsync(HttpMethod.Post, "/api/v1/admin/renewals", token, new { name = "x", renewsOn = "2027-01-01", repeat = "Yearly" }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var row = (await ActionsAsync(a => a.AdminUserId == who)).Should().ContainSingle().Subject;
        row.Action.Should().Be("Refused: Added renewal");
        row.StatusCode.Should().Be(403);
    }

    [Fact]
    public async Task Only_a_Super_Admin_reads_the_log() =>
        (await SendAsync(HttpMethod.Get, "/api/v1/admin/actions", null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

    [Theory]
    [InlineData(null)]
    [InlineData("not-the-key")]
    public async Task Rent_and_Marketplace_cannot_write_to_the_log_without_the_key(string? key)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/internal/admin-actions")
        {
            Content = JsonContent.Create(new { area = "Rent", method = "PUT", path = "/api/v1/admin/rental-categories/1", action = "Edited rent category", statusCode = 200 }),
        };
        if (key is not null)
        {
            request.Headers.Add(InternalApiSettings.HeaderName, key);
        }

        (await _client.SendAsync(request)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Rent_and_Marketplace_write_to_the_log_with_the_key_and_the_name_comes_from_the_account()
    {
        var (id, email) = await NewSuperAdminAsync(factory, _client);
        var key = factory.Services.GetRequiredService<IOptions<InternalApiSettings>>().Value.Key;
        var target = Guid.NewGuid().ToString();

        async Task<HttpStatusCode> Report(string area)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/internal/admin-actions")
            {
                Content = JsonContent.Create(new
                {
                    adminUserId = id, adminEmail = "someone-else@example.com", area, method = "PUT",
                    path = $"/api/v1/admin/rental-categories/{target}", action = "Edited rent category", target, statusCode = 200, ip = "10.1.2.3",
                }),
            };
            request.Headers.Add(InternalApiSettings.HeaderName, key);
            return (await _client.SendAsync(request)).StatusCode;
        }

        (await Report("Rent")).Should().Be(HttpStatusCode.NoContent);
        (await Report("Marketplace")).Should().Be(HttpStatusCode.NoContent);
        (await Report("Service")).Should().Be(HttpStatusCode.BadRequest, "the Service logs its own actions");

        var rows = await ActionsAsync(a => a.Target == target);
        rows.Select(a => a.Area).Should().BeEquivalentTo(["Rent", "Marketplace"]);
        rows.Should().AllSatisfy(a => a.AdminName.Should().Be($"Asha Admin · {email}"));
    }
}

/// <summary>The emergency switch: with two-step sign-in off, a Super Admin's password alone signs in, and that is logged.</summary>
public class AdminTwoFactorSwitchedOffTests(AdminTwoFactorSwitchedOffTests.Factory factory)
    : IClassFixture<AdminTwoFactorSwitchedOffTests.Factory>
{
    public class Factory : ZunoApiFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?> { ["Security:AdminTwoFactorRequired"] = "false" }));
        }
    }

    [Fact]
    public async Task The_password_alone_signs_a_Super_Admin_in()
    {
        var client = factory.CreateClient();
        var (id, email) = await AdminSecurityEndpointsTests.NewSuperAdminAsync(factory, client);

        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new { emailOrPhone = email, password = "Str0ng!Pass" });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var data = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
        data.GetProperty("accessToken").GetString().Should().NotBeNullOrEmpty();
        data.GetProperty("requiresTwoFactor").GetBoolean().Should().BeFalse();

        using var scope = factory.Services.CreateScope();
        (await scope.ServiceProvider.GetRequiredService<ZunoDbContext>().AdminActions.AnyAsync(a =>
            a.AdminUserId == id && a.Action == "Signed in (two-step sign-in is switched off)")).Should().BeTrue();
    }
}
