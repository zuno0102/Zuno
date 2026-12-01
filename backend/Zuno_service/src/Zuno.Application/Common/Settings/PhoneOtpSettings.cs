using System.ComponentModel.DataAnnotations;

namespace Zuno.Application.Common.Settings;

/// <summary>The one-time code that proves a mobile number is the person's own (section <c>PhoneOtp</c>).</summary>
public class PhoneOtpSettings
{
    public const string SectionName = "PhoneOtp";

    /// <summary>
    /// <c>Off</c>: no code is asked for, as before this check existed. <c>Test</c>: no SMS is sent
    /// and the code goes back to the app to show, for local runs. <c>Fast2Sms</c>: a real SMS.
    /// </summary>
    [Required]
    public string Mode { get; set; } = PhoneOtpModes.Off;

    /// <summary>The Fast2SMS API key. A secret: set in the host's environment, never in a file in the repo.</summary>
    public string? Fast2SmsApiKey { get; set; }

    [Required]
    public string Fast2SmsUrl { get; set; } = "https://www.fast2sms.com/dev/bulkV2";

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

    /// <summary>The most codes one signed-in account can be sent in an hour, over all its numbers.</summary>
    [Range(1, 100)]
    public int MaxSendsPerHour { get; set; } = 5;

    /// <summary>The most codes one number is sent in an hour, so nobody can flood someone else's phone.</summary>
    [Range(1, 100)]
    public int MaxSendsPerNumberPerHour { get; set; } = 10;

    /// <summary>The most SMS sent in one India day, so fake sign-ups can't empty the provider's wallet.</summary>
    [Range(1, 100000)]
    public int MaxSmsPerDay { get; set; } = 120;

    public bool IsOn => Mode != PhoneOtpModes.Off;
}

public static class PhoneOtpModes
{
    public const string Off = "Off";

    public const string Test = "Test";

    public const string Fast2Sms = "Fast2Sms";

    public static readonly string[] All = [Off, Test, Fast2Sms];
}
