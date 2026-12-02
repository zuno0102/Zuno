using Microsoft.Extensions.Logging;
using Zuno.Rent.Application.Common;

namespace Zuno.Rent.Infrastructure.Services;

/// <summary>
/// Sends no SMS: the code goes back to the app to show, so the whole verify-then-book flow runs on a
/// developer's machine and in tests. On a live server Firebase sends the code from the app instead.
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
