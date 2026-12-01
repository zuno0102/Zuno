using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;

namespace Zuno.Api.IntegrationTests;

/// <summary>A host with the mobile check on, in Test mode: the code comes back in the reply instead of an SMS.</summary>
public class PhoneCheckApiFactory : ZunoApiFactory
{
    protected override string PhoneOtpMode => "Test";
}

/// <summary>
/// Sign-up and account confirmation with the SMS code, end to end through the real database: no
/// account without the right code, and the account's mobile marked confirmed once it is given.
/// </summary>
public class PhoneCheckEndpointsTests(PhoneCheckApiFactory factory) : IClassFixture<PhoneCheckApiFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    private static Dictionary<string, object?> Form(string phone) => new()
    {
        ["email"] = $"{Guid.NewGuid():N}@example.com",
        ["phoneNumber"] = phone,
        ["password"] = "Str0ng!Pass",
        ["firstName"] = "Priya",
        ["lastName"] = "Nair",
        ["role"] = "BusinessOwner",
    };

    private static async Task<JsonElement> DataAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("data");
    }

    private static async Task<string> MessageAsync(HttpResponseMessage response) =>
        (await response.Content.ReadAsStringAsync());

    [Fact]
    public async Task SignUp_WithTheRightCode_CreatesTheAccountWithItsMobileConfirmed()
    {
        var form = Form(TestPhone.Next());

        var sent = await _client.PostAsJsonAsync("/api/v1/auth/register/send-code", form);
        sent.StatusCode.Should().Be(HttpStatusCode.OK);
        var sentData = await DataAsync(sent);
        sentData.GetProperty("required").GetBoolean().Should().BeTrue();
        var code = sentData.GetProperty("testCode").GetString();
        code.Should().MatchRegex(@"^\d{6}$");

        form["phoneCode"] = code;
        var registered = await _client.PostAsJsonAsync("/api/v1/auth/register", form);

        registered.StatusCode.Should().Be(HttpStatusCode.OK);
        (await DataAsync(registered)).GetProperty("user").GetProperty("phoneNumberConfirmed").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task SignUp_WithoutACode_CreatesNoAccount()
    {
        var form = Form(TestPhone.Next());
        await _client.PostAsJsonAsync("/api/v1/auth/register/send-code", form);

        var registered = await _client.PostAsJsonAsync("/api/v1/auth/register", form);

        registered.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await MessageAsync(registered)).Should().Contain("Enter the 6-digit code we sent to your mobile.");

        // Nothing was made: the email is still free for a sign-up (with another number, as the same
        // one is in its 30-second resend wait).
        form["phoneNumber"] = TestPhone.Next();
        var again = await _client.PostAsJsonAsync("/api/v1/auth/register/send-code", form);
        again.StatusCode.Should().Be(HttpStatusCode.OK, "no account was created with that email");
    }

    [Fact]
    public async Task SignUp_WithAWrongCode_SaysHowManyTriesAreLeft()
    {
        var form = Form(TestPhone.Next());
        var code = (await DataAsync(await _client.PostAsJsonAsync("/api/v1/auth/register/send-code", form)))
            .GetProperty("testCode").GetString();

        form["phoneCode"] = code == "000000" ? "111111" : "000000";
        var registered = await _client.PostAsJsonAsync("/api/v1/auth/register", form);

        registered.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await MessageAsync(registered)).Should().Contain("That code is wrong. 2 tries left.");
    }

    [Fact]
    public async Task SendCode_ForAFormThatWouldBeRefused_SendsNothing()
    {
        var form = Form(TestPhone.Next());
        form["password"] = "short";

        var sent = await _client.PostAsJsonAsync("/api/v1/auth/register/send-code", form);

        sent.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task SignedIn_ConfirmsANewNumber_AndMeSaysItIsConfirmed()
    {
        var form = Form(TestPhone.Next());
        form["phoneCode"] = (await DataAsync(await _client.PostAsJsonAsync("/api/v1/auth/register/send-code", form)))
            .GetProperty("testCode").GetString();
        var token = (await DataAsync(await _client.PostAsJsonAsync("/api/v1/auth/register", form)))
            .GetProperty("accessToken").GetString();

        var newNumber = TestPhone.Next();
        var sent = await SendAuthorized(HttpMethod.Post, "/api/v1/auth/me/phone/send-code", token, new { phone = newNumber });
        sent.StatusCode.Should().Be(HttpStatusCode.OK);
        var code = (await DataAsync(sent)).GetProperty("testCode").GetString();

        var verified = await SendAuthorized(HttpMethod.Post, "/api/v1/auth/me/phone/verify", token, new { phone = newNumber, code });
        verified.StatusCode.Should().Be(HttpStatusCode.OK);

        var mine = await DataAsync(await SendAuthorized(HttpMethod.Get, "/api/v1/auth/me/phone", token, null));
        mine.GetProperty("phone").GetString().Should().Be(newNumber);
        mine.GetProperty("confirmed").GetBoolean().Should().BeTrue();
        mine.GetProperty("checkOn").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task MyPhone_NeedsSignIn()
    {
        var response = await _client.GetAsync("/api/v1/auth/me/phone");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    private Task<HttpResponseMessage> SendAuthorized(HttpMethod method, string url, string? token, object? body)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Add("Authorization", $"Bearer {token}");
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return _client.SendAsync(request);
    }
}
