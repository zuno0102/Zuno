using System.ComponentModel.DataAnnotations;

namespace Zuno.Rent.Application.Common;

/// <summary>The one-time code a customer's mobile is checked with before a rent booking (section <c>PhoneOtp</c>).</summary>
public class PhoneOtpSettings
{
    public const string SectionName = "PhoneOtp";

    /// <summary>
    /// How the code reaches the customer. <c>Test</c> sends nothing and hands the code back to the app
    /// to show — for local runs and tests. <c>Fast2Sms</c> sends a real SMS and needs
    /// <see cref="Fast2SmsApiKey"/>.
    /// </summary>
    [Required]
    public string Mode { get; set; } = PhoneOtpModes.Test;

    /// <summary>
    /// The Fast2SMS key. A secret: set only in the host's environment (<c>PhoneOtp__Fast2SmsApiKey</c>)
    /// or user-secrets, never in a settings file, and never logged.
    /// </summary>
    public string? Fast2SmsApiKey { get; set; }

    public string Fast2SmsUrl { get; set; } = "https://www.fast2sms.com/dev/bulkV2";

    /// <summary>
    /// The most codes sent in one India day, over everybody — so a wave of fake requests cannot empty
    /// the SMS wallet. Past it, nobody is sent a code until the next day.
    /// </summary>
    [Range(1, 10000)]
    public int MaxSmsPerDay { get; set; } = 30;

    [Range(4, 8)]
    public int CodeLength { get; set; } = 6;

    /// <summary>How long a code works.</summary>
    [Range(1, 60)]
    public int ExpiryMinutes { get; set; } = 5;

    /// <summary>Wrong codes allowed before a new one must be asked for.</summary>
    [Range(1, 10)]
    public int MaxAttempts { get; set; } = 3;

    /// <summary>The wait before another code can be sent to the same number.</summary>
    [Range(0, 600)]
    public int ResendSeconds { get; set; } = 30;

    /// <summary>The most codes one customer can be sent in an hour, over all their numbers.</summary>
    [Range(1, 100)]
    public int MaxSendsPerHour { get; set; } = 5;

    /// <summary>
    /// The most codes one number is sent in an hour, over every customer — so many accounts together
    /// cannot flood somebody else's phone with messages.
    /// </summary>
    [Range(1, 100)]
    public int MaxSendsPerNumberPerHour { get; set; } = 10;
}

public static class PhoneOtpModes
{
    public const string Test = "Test";

    public const string Fast2Sms = "Fast2Sms";

    /// <summary>Whether the settings can start: a known mode, and a key when the mode sends real SMS.</summary>
    public static bool IsValid(PhoneOtpSettings settings) =>
        settings.Mode == Test
        || (settings.Mode == Fast2Sms && !string.IsNullOrWhiteSpace(settings.Fast2SmsApiKey));
}

/// <summary>What the customer is told when no SMS could go out, whatever the reason.</summary>
public static class PhoneOtpMessages
{
    public const string NotSent = "We couldn't send the SMS just now. Check the number, or try again in a few minutes.";
}
