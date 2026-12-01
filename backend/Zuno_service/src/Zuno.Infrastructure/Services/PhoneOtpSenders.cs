using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Zuno.Application.Common.Interfaces;
using Zuno.Application.Common.Settings;
using Zuno.Application.Modules.Authentication.PhoneCheck;
using Zuno.Domain.Exceptions;

namespace Zuno.Infrastructure.Services;

/// <summary>Sends no SMS: the code goes back to the app to show. For local runs and tests only.</summary>
public class TestPhoneOtpSender(ILogger<TestPhoneOtpSender> logger) : IPhoneOtpSender
{
    public bool ShowsCode => true;

    public Task SendAsync(string phone, string code, CancellationToken cancellationToken)
    {
        // The number masked and the code left out: logs are read by more people than the owner.
        logger.LogInformation("Test mobile code made for ******{LastFour}; no SMS sent.", phone[^4..]);
        return Task.CompletedTask;
    }
}

/// <summary>
/// Sends the code by SMS through Fast2SMS's OTP route. Any failure becomes one message the person
/// can act on; the provider's own reply goes to the log, never the key or the code.
/// </summary>
public class Fast2SmsOtpSender(
    HttpClient http,
    IOptions<PhoneOtpSettings> settings,
    ILogger<Fast2SmsOtpSender> logger) : IPhoneOtpSender
{
    public bool ShowsCode => false;

    public async Task SendAsync(string phone, string code, CancellationToken cancellationToken)
    {
        var options = settings.Value;
        var lastFour = phone[^4..];

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, options.Fast2SmsUrl)
            {
                Content = JsonContent.Create(new { route = "otp", variables_values = code, numbers = phone }),
            };
            request.Headers.TryAddWithoutValidation("authorization", options.Fast2SmsApiKey);

            using var response = await http.SendAsync(request, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            if (response.IsSuccessStatusCode && Accepted(body))
            {
                logger.LogInformation("SMS code sent to ******{LastFour}.", lastFour);
                return;
            }

            logger.LogWarning(
                "Fast2SMS refused the code for ******{LastFour}: {Status} {Reply}",
                lastFour, (int)response.StatusCode, Shorten(body));
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or JsonException)
        {
            logger.LogWarning(exception, "Fast2SMS could not be reached for ******{LastFour}.", lastFour);
        }

        throw new DomainException(PhoneCodes.CouldNotSend);
    }

    /// <summary>Fast2SMS answers <c>{"return": true, ...}</c> when it took the message.</summary>
    private static bool Accepted(string body)
    {
        try
        {
            using var json = JsonDocument.Parse(body);
            return json.RootElement.ValueKind == JsonValueKind.Object
                && json.RootElement.TryGetProperty("return", out var accepted)
                && accepted.ValueKind == JsonValueKind.True;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static string Shorten(string body) => body.Length <= 300 ? body : body[..300];
}
