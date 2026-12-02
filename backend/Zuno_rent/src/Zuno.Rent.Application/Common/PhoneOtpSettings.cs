using System.ComponentModel.DataAnnotations;

namespace Zuno.Rent.Application.Common;

/// <summary>The one-time code a customer's mobile is checked with before a rent booking (section <c>PhoneOtp</c>).</summary>
public class PhoneOtpSettings
{
    public const string SectionName = "PhoneOtp";

    /// <summary>
    /// How the code reaches the customer. <c>Test</c> sends nothing and hands the code back to the app
    /// to show — for local runs and tests. <c>Firebase</c>: the app has Google send and check the code,
    /// and this server checks Google's signed proof. Another provider fits in as one more mode with
    /// its own <see cref="IPhoneOtpSender"/>.
    /// </summary>
    [Required]
    public string Mode { get; set; } = PhoneOtpModes.Test;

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

    public const string Firebase = "Firebase";

    /// <summary>A provider removed in 1.26; a host still set to it runs as <see cref="Test"/>.</summary>
    public const string RemovedFast2Sms = "Fast2Sms";

    /// <summary>Whether the settings can start: a known mode, and the project when it is Firebase.</summary>
    public static bool IsValid(PhoneOtpSettings settings) =>
        settings.Mode == Test
        || (settings.Mode == Firebase && !string.IsNullOrWhiteSpace(settings.FirebaseProjectId));
}
