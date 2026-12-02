using System.ComponentModel.DataAnnotations;

namespace Zuno.Application.Common.Settings;

/// <summary>How emails leave the server (section <c>Email</c>).</summary>
public class EmailSettings
{
    public const string SectionName = "Email";

    /// <summary>
    /// <c>Log</c>: nothing is sent, the email is only logged (the default until a provider is set).
    /// <c>Smtp</c>: sent through any SMTP service, such as Brevo, SendGrid, Amazon SES or Gmail.
    /// </summary>
    [Required]
    public string Provider { get; set; } = EmailProviders.Log;

    public string? Host { get; set; }

    [Range(1, 65535)]
    public int Port { get; set; } = 587;

    /// <summary>STARTTLS on 587, which every common provider uses.</summary>
    public bool UseSsl { get; set; } = true;

    public string? Username { get; set; }

    /// <summary>A secret: set in the host's environment, never in a file in the repo.</summary>
    public string? Password { get; set; }

    /// <summary>The address emails come from; the provider must allow it.</summary>
    public string? FromAddress { get; set; }

    public string FromName { get; set; } = "Zuno";

    /// <summary>The page a reset link opens; the token is added as <c>?token=</c>.</summary>
    [Required]
    public string ResetPasswordUrl { get; set; } = "https://zuno-infinite-service.vercel.app/reset-password.html";

    [Range(1, 120)]
    public int TimeoutSeconds { get; set; } = 15;
}

public static class EmailProviders
{
    public const string Log = "Log";

    public const string Smtp = "Smtp";

    public static readonly string[] All = [Log, Smtp];
}
