using System.ComponentModel.DataAnnotations;

namespace Zuno.Application.Common.Settings;

/// <summary>The one-time code that proves a mobile number is the person's own (section <c>PhoneOtp</c>).</summary>
public class PhoneOtpSettings
{
    public const string SectionName = "PhoneOtp";

    /// <summary>
    /// <c>Off</c>: no code is asked for, as before this check existed. <c>Test</c>: no SMS is sent
    /// and the code goes back to the app to show, for local runs and tests. <c>Firebase</c>: the app
    /// has Google send and check the code, and the server checks Google's signed proof. Another
    /// provider fits in as one more mode with its own <c>IPhoneOtpSender</c>.
    /// </summary>
    [Required]
    public string Mode { get; set; } = PhoneOtpModes.Off;

    /// <summary>
    /// The Firebase project whose phone sign-in proves the number (Mode <c>Firebase</c>). Not a secret:
    /// only tokens Google signed for this project are accepted.
    /// </summary>
    public string? FirebaseProjectId { get; set; }

    /// <summary>How old a Firebase proof may be, from the moment the code was typed.</summary>
    [Range(1, 60)]
    public int FirebaseProofMinutes { get; set; } = 10;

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

    public bool IsOn => Mode != PhoneOtpModes.Off;
}

public static class PhoneOtpModes
{
    public const string Off = "Off";

    public const string Test = "Test";

    public const string Firebase = "Firebase";

    public static readonly string[] All = [Off, Test, Firebase];

    /// <summary>A provider removed in 1.26; a host still set to it runs as <see cref="Off"/>.</summary>
    public const string RemovedFast2Sms = "Fast2Sms";
}
