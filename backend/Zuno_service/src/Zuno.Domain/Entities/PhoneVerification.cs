using Zuno.Domain.Common;

namespace Zuno.Domain.Entities;

/// <summary>
/// A one-time code sent to a mobile number, so the person proves the number is theirs: before an
/// account is created with it, or when a signed-in account confirms or changes its number. One row
/// per owner and number; the row goes once the code is used.
/// </summary>
public class PhoneVerification : BaseEntity
{
    /// <summary>
    /// Whose code it is: <see cref="PhoneVerificationFields.SignUpOwner"/> before an account exists,
    /// otherwise the account's id. A sign-up code can only create an account; an account's code
    /// can only confirm that account's number.
    /// </summary>
    public string OwnerKey { get; set; } = string.Empty;

    /// <summary>The 10 digits of the mobile.</summary>
    public string Phone { get; set; } = string.Empty;

    /// <summary>A hash of the code last sent. The code itself is never stored.</summary>
    public string? CodeHash { get; set; }

    public DateTimeOffset? CodeExpiresAt { get; set; }

    /// <summary>Wrong codes typed against the code last sent.</summary>
    public int Attempts { get; set; }

    public DateTimeOffset? LastSentAt { get; set; }

    /// <summary>When the hour of sends being counted started, so one number can't be sent code after code.</summary>
    public DateTimeOffset? SendWindowStartedAt { get; set; }

    public int SendsInWindow { get; set; }
}

/// <summary>The shape of a verification, used the same way by the code and the database.</summary>
public static class PhoneVerificationFields
{
    public const string SignUpOwner = "signup";

    public const int OwnerKeyMaxLength = 40;

    public const int PhoneLength = 10;

    public const int CodeHashMaxLength = 128;

    public static string AccountOwner(Guid userId) => userId.ToString("N");
}
