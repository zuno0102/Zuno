namespace Zuno.Application.Common.Interfaces;

/// <summary>Sends the one-time code that proves a mobile number is the person's own.</summary>
public interface IPhoneOtpSender
{
    /// <summary>No SMS is really sent, so the code goes back to the app to show (local runs only).</summary>
    bool ShowsCode { get; }

    /// <summary>Sends the code. Throws a <c>DomainException</c> the person can read when it can't be sent.</summary>
    Task SendAsync(string phone, string code, CancellationToken cancellationToken);
}
