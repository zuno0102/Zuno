namespace Zuno.Domain.Entities;

/// <summary>
/// One thing a Super Admin did on the admin website (approved a business, saved a price…), or a
/// Super Admin sign-in. Written after the request succeeded, never with the request's body: the
/// log says who did what and when, not the values they typed.
/// </summary>
public class AdminAction
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public DateTimeOffset At { get; set; }

    /// <summary>Null for a failed sign-in to an account that is not known.</summary>
    public Guid? AdminUserId { get; set; }

    public string AdminName { get; set; } = string.Empty;

    /// <summary>Which server it happened on: Service, Rent or Marketplace.</summary>
    public string Area { get; set; } = AdminActionAreas.Service;

    public string Method { get; set; } = string.Empty;

    public string Path { get; set; } = string.Empty;

    /// <summary>A readable label, like "Approved business".</summary>
    public string Action { get; set; } = string.Empty;

    /// <summary>The id or name of what it was done to, when known.</summary>
    public string? Target { get; set; }

    public int StatusCode { get; set; }

    public string? Ip { get; set; }
}

public static class AdminActionAreas
{
    public const string Service = "Service";
    public const string Rent = "Rent";
    public const string Marketplace = "Marketplace";

    public static readonly string[] All = [Service, Rent, Marketplace];
}

/// <summary>The shape of an admin action, used the same way by the code and the database.</summary>
public static class AdminActionFields
{
    public const int NameMaxLength = 200;
    public const int MethodMaxLength = 10;
    public const int PathMaxLength = 300;
    public const int ActionMaxLength = 120;
    public const int TargetMaxLength = 200;
    public const int IpMaxLength = 45;
}

/// <summary>
/// The step between a right password and a signed-in Super Admin: a single-use ticket that lives a
/// few minutes, so the second step can't be skipped or a ticket used twice. Only a hash is kept.
/// </summary>
public class TwoFactorChallenge
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid UserId { get; set; }

    public string TokenHash { get; set; } = string.Empty;

    /// <summary>Login (enter a code) or Setup (first time: link the authenticator app).</summary>
    public string Purpose { get; set; } = TwoFactorPurposes.Login;

    /// <summary>The new secret while being set up, encrypted; moved to the user once a code proves it.</summary>
    public string? PendingSecret { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset? UsedAt { get; set; }

    public int Attempts { get; set; }
}

public static class TwoFactorPurposes
{
    public const string Login = "Login";
    public const string Setup = "Setup";
}

/// <summary>One of a Super Admin's backup codes, for when the phone is lost. Single use; only a hash is kept.</summary>
public class TwoFactorRecoveryCode
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid UserId { get; set; }

    public string CodeHash { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? UsedAt { get; set; }
}
