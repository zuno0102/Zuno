using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;

namespace Zuno.Api.IntegrationTests;

/// <summary>
/// Deleting an account through the API and a real database: sign-in required, the password asked
/// again, the account unusable afterwards, and its email and mobile free to sign up again.
/// </summary>
public class DeleteAccountEndpointsTests(ZunoApiFactory factory) : IClassFixture<ZunoApiFactory>
{
    private const string Password = "Str0ng!Pass";

    private readonly HttpClient _client = factory.CreateClient();

    private static object Form(string email, string phone) => new
    {
        email,
        phoneNumber = phone,
        password = Password,
        firstName = "Asha",
        lastName = "Rao",
        role = "Customer",
    };

    private async Task<string> RegisterAsync(string email, string phone)
    {
        var response = await _client.PostAsJsonAsync("/api/v1/auth/register", Form(email, phone));
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("data").GetProperty("accessToken").GetString()!;
    }

    private Task<HttpResponseMessage> DeleteAsync(string? token, string password)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/me/delete")
        {
            Content = JsonContent.Create(new { password, confirm = true }),
        };
        if (token is not null)
        {
            request.Headers.Add("Authorization", $"Bearer {token}");
        }

        return _client.SendAsync(request);
    }

    [Fact]
    public async Task Delete_NeedsSignIn()
    {
        var response = await DeleteAsync(null, Password);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Delete_WithTheWrongPassword_IsRefusedAndTheAccountStays()
    {
        var email = $"{Guid.NewGuid():N}@example.com";
        var token = await RegisterAsync(email, TestPhone.Next());

        var response = await DeleteAsync(token, "Wr0ng!Pass");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Contain("That password is wrong.");
        var login = await _client.PostAsJsonAsync("/api/v1/auth/login", new { emailOrPhone = email, password = Password });
        login.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Delete_EndsTheAccount_AndFreesItsEmailAndMobile()
    {
        var email = $"{Guid.NewGuid():N}@example.com";
        var phone = TestPhone.Next();
        var token = await RegisterAsync(email, phone);

        var response = await DeleteAsync(token, Password);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent, await response.Content.ReadAsStringAsync());

        var login = await _client.PostAsJsonAsync("/api/v1/auth/login", new { emailOrPhone = email, password = Password });
        login.IsSuccessStatusCode.Should().BeFalse("the deleted account can't sign in");

        // The same person can come back as a new account.
        await RegisterAsync(email, phone);
    }
}
