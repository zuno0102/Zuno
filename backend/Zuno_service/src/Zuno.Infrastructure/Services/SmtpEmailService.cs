using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Zuno.Application.Common.Interfaces;
using Zuno.Application.Common.Settings;

namespace Zuno.Infrastructure.Services;

/// <summary>One email, ready to go: kept apart from how it is sent, so the wording can be tested.</summary>
public sealed record OutgoingEmail(string To, string Subject, string Text, string Html);

/// <summary>Hands an email to the provider. Throws on failure; <see cref="SmtpEmailService"/> catches.</summary>
public interface IMailTransport
{
    Task SendAsync(OutgoingEmail email, CancellationToken cancellationToken);
}

/// <summary>Sends through SMTP (STARTTLS), which Brevo, SendGrid, Amazon SES and Gmail all accept.</summary>
public class SmtpMailTransport(IOptions<EmailSettings> settings) : IMailTransport
{
    public async Task SendAsync(OutgoingEmail email, CancellationToken cancellationToken)
    {
        var options = settings.Value;
        using var message = new MailMessage
        {
            From = new MailAddress(options.FromAddress!, options.FromName),
            Subject = email.Subject,
            Body = email.Text,
            IsBodyHtml = false,
        };
        message.To.Add(email.To);
        message.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(email.Html, null, "text/html"));

        using var client = new SmtpClient(options.Host, options.Port)
        {
            EnableSsl = options.UseSsl,
            DeliveryMethod = SmtpDeliveryMethod.Network,
            Timeout = options.TimeoutSeconds * 1000,
            Credentials = string.IsNullOrEmpty(options.Username)
                ? null
                : new NetworkCredential(options.Username, options.Password),
        };
        await client.SendMailAsync(message, cancellationToken);
    }
}

/// <summary>
/// Sends Zuno's emails through a real provider. Never throws, per <see cref="IEmailService"/>: a
/// failed email is logged (address masked, reset token never written) and the caller carries on.
/// </summary>
public class SmtpEmailService(
    IMailTransport transport,
    IOptions<EmailSettings> settings,
    ILogger<SmtpEmailService> logger) : IEmailService
{
    public Task SendWelcomeEmailAsync(string toEmail, string firstName, CancellationToken cancellationToken) =>
        SendAsync(EmailTemplates.Welcome(toEmail, firstName), cancellationToken);

    public Task SendPasswordResetEmailAsync(string toEmail, string resetToken, CancellationToken cancellationToken) =>
        SendAsync(EmailTemplates.PasswordReset(toEmail, settings.Value.ResetPasswordUrl, resetToken), cancellationToken);

    public Task SendWorkerInvitationEmailAsync(string toEmail, string businessName, CancellationToken cancellationToken) =>
        SendAsync(EmailTemplates.WorkerInvitation(toEmail, businessName), cancellationToken);

    public Task SendBookingCreatedEmailAsync(string toEmail, string serviceName, CancellationToken cancellationToken) =>
        SendAsync(EmailTemplates.BookingCreated(toEmail, serviceName), cancellationToken);

    public Task SendBookingCompletedEmailAsync(string toEmail, string businessName, CancellationToken cancellationToken) =>
        SendAsync(EmailTemplates.BookingCompleted(toEmail, businessName), cancellationToken);

    public Task SendRenewalReminderAsync(string toEmail, string itemName, string message, string? url, CancellationToken cancellationToken) =>
        SendAsync(EmailTemplates.RenewalReminder(toEmail, itemName, message, url), cancellationToken);

    private async Task SendAsync(OutgoingEmail email, CancellationToken cancellationToken)
    {
        try
        {
            await transport.SendAsync(email, cancellationToken);
            logger.LogInformation("[Email] \"{Subject}\" sent to {ToEmail}", email.Subject, EmailService.Mask(email.To));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(
                "[Email] \"{Subject}\" to {ToEmail} was not sent: {Reason}",
                email.Subject, EmailService.Mask(email.To), exception.GetType().Name + ": " + exception.Message);
        }
    }
}

/// <summary>The words of each email, as plain text and simple HTML.</summary>
public static class EmailTemplates
{
    public static OutgoingEmail Welcome(string to, string firstName) => Build(
        to,
        "Welcome to Zuno",
        $"Hi {firstName},",
        "Your Zuno account is ready. Book local services, rent for your event and shop from businesses near you, all in one app.");

    public static OutgoingEmail PasswordReset(string to, string resetUrl, string token)
    {
        var link = $"{resetUrl}?token={Uri.EscapeDataString(token)}";
        return Build(
            to,
            "Reset your Zuno password",
            "Reset your password",
            "Someone asked to reset the password for this Zuno account. If it was you, open the link below and choose a new password. The link works for 30 minutes.",
            ("Choose a new password", link),
            "If you didn't ask for this, ignore this email. Your password stays the same.");
    }

    public static OutgoingEmail WorkerInvitation(string to, string businessName) => Build(
        to,
        $"{businessName} invited you to work with them on Zuno",
        $"{businessName} invited you",
        $"{businessName} wants to add you to their workers on Zuno. Open the Zuno app and go to your invites to accept or decline.");

    public static OutgoingEmail BookingCreated(string to, string serviceName) => Build(
        to,
        $"New booking: {serviceName}",
        "You have a new booking",
        $"A customer booked {serviceName}. Open the Zuno app to see the details and confirm it.");

    public static OutgoingEmail BookingCompleted(string to, string businessName) => Build(
        to,
        $"Your booking with {businessName} is complete",
        "Your booking is complete",
        $"{businessName} marked your booking as done. Open the Zuno app to rate the service.");

    public static OutgoingEmail RenewalReminder(string to, string itemName, string message, string? url) => Build(
        to,
        $"Renewal due: {itemName}",
        "A renewal is coming up",
        message + " After you renew it, mark it Renewed on the admin page so the next date is set.",
        url is null ? null : ("Renew it", url));

    private static OutgoingEmail Build(
        string to, string subject, string heading, string body, (string Label, string Url)? action = null, string? footnote = null)
    {
        var text = $"{heading}\n\n{body}\n"
            + (action is { } a ? $"\n{a.Label}: {a.Url}\n" : string.Empty)
            + (footnote is null ? string.Empty : $"\n{footnote}\n")
            + "\nZuno";

        Func<string?, string?> e = WebUtility.HtmlEncode;
        var html = "<div style=\"font-family:Arial,sans-serif;max-width:520px;margin:0 auto;color:#10232b\">"
            + $"<h2 style=\"color:#0d6b6b\">{e(heading)}</h2><p style=\"line-height:1.5\">{e(body)}</p>"
            + (action is { } b
                ? $"<p><a href=\"{e(b.Url)}\" style=\"display:inline-block;background:#0d6b6b;color:#fff;padding:12px 20px;border-radius:8px;text-decoration:none\">{e(b.Label)}</a></p>"
                : string.Empty)
            + (footnote is null ? string.Empty : $"<p style=\"color:#557079;font-size:13px\">{e(footnote)}</p>")
            + "<p style=\"color:#557079;font-size:13px\">Zuno</p></div>";

        return new OutgoingEmail(to, subject, text, html);
    }
}
