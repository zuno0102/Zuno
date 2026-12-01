using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Zuno.Rent.Application.Common;
using Zuno.Rent.Domain.Exceptions;

namespace Zuno.Rent.Infrastructure.Services;

/// <summary>
/// Sends no SMS: the code goes back to the app to show, so the whole verify-then-book flow runs on a
/// developer's machine and in tests without spending SMS. <see cref="Fast2SmsOtpSender"/> takes its
/// place on a live server.
/// </summary>
public class TestPhoneOtpSender(ILogger<TestPhoneOtpSender> logger) : IPhoneOtpSender
{
    public bool ShowsCode => true;

    public Task SendAsync(string phone, string code, CancellationToken cancellationToken)
    {
        // The number masked and the code left out: logs are read by more people than the customer.
        logger.LogInformation("Test mobile code made for ******{LastFour}; no SMS sent.", phone[^4..]);
        return Task.CompletedTask;
    }
}

/// <summary>
/// Sends the code as a real SMS through Fast2SMS's OTP route, whose wording ("Your OTP: 123456") and
/// sender are set by Fast2SMS. The code is never shown in the app.
/// </summary>
/// <remarks>
/// Every failure — the provider refusing, an error status, no answer in time — becomes the same
/// customer message: they can do nothing about which one it was, and the log has the detail. The key
/// and the code never reach the log.
/// </remarks>
public class Fast2SmsOtpSender(
    HttpClient http,
    IOptions<PhoneOtpSettings> settings,
    ILogger<Fast2SmsOtpSender> logger) : IPhoneOtpSender
{
    /// <summary>Long enough for a slow provider, short enough that the customer is not left waiting.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    public bool ShowsCode => false;

    public async Task SendAsync(string phone, string code, CancellationToken cancellationToken)
    {
        var masked = phone[^4..];
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, settings.Value.Fast2SmsUrl)
            {
                Content = JsonContent.Create(new { route = "otp", variables_values = code, numbers = phone }),
            };
            request.Headers.TryAddWithoutValidation("authorization", settings.Value.Fast2SmsApiKey);

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(Timeout);
            using var response = await http.SendAsync(request, timeout.Token);
            var body = await response.Content.ReadAsStringAsync(timeout.Token);

            if (response.IsSuccessStatusCode && Accepted(body))
            {
                logger.LogInformation("Mobile code sent by SMS to ******{LastFour}.", masked);
                return;
            }

            logger.LogWarning(
                "Fast2SMS did not send the code to ******{LastFour}: {Status} {Message}",
                masked, (int)response.StatusCode, ProviderMessage(body));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException)
        {
            logger.LogWarning("Fast2SMS could not be reached for ******{LastFour}: {Error}", masked, ex.GetType().Name);
        }

        throw new DomainException(PhoneOtpMessages.NotSent);
    }

    private static bool Accepted(string body)
    {
        try
        {
            using var json = JsonDocument.Parse(body);
            return json.RootElement.TryGetProperty("return", out var accepted) && accepted.ValueKind == JsonValueKind.True;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>The provider's own reason, for the log. Its reply holds no secret, only clipped in case it is long.</summary>
    private static string ProviderMessage(string body)
    {
        try
        {
            using var json = JsonDocument.Parse(body);
            if (json.RootElement.TryGetProperty("message", out var message))
            {
                var text = message.ValueKind == JsonValueKind.Array
                    ? string.Join(" ", message.EnumerateArray().Select(m => m.ToString()))
                    : message.ToString();
                return text.Length > 200 ? text[..200] : text;
            }
        }
        catch (JsonException)
        {
        }

        return body.Length > 200 ? body[..200] : body;
    }
}
