namespace Zuno.Domain.Enums;

// Stored values: append-only, never renumber.

/// <summary>What kind of thing somebody reported.</summary>
public enum ReportContentType : short
{
    /// <summary>A Marketplace post or advert.</summary>
    Post = 1,

    /// <summary>A rating or review, of a service booking or a rent order.</summary>
    Review = 2,

    /// <summary>One message in a conversation.</summary>
    Message = 3,

    /// <summary>A business's public profile.</summary>
    BusinessProfile = 4,

    /// <summary>A service a business offers.</summary>
    Service = 5,

    /// <summary>A rent item.</summary>
    RentItem = 6,

    /// <summary>A person, for what they do rather than one thing they wrote.</summary>
    User = 7,
}

/// <summary>Why it was reported.</summary>
public enum ReportReason : short
{
    Spam = 1,

    ScamOrFraud = 2,

    OffensiveOrAbusive = 3,

    Misleading = 4,

    ProhibitedItem = 5,

    Other = 6,
}

/// <summary>Where a report stands with the Super Admin.</summary>
public enum ReportStatus : short
{
    Open = 1,

    /// <summary>The content was taken down.</summary>
    ActionTaken = 2,

    /// <summary>Looked at and left up.</summary>
    Dismissed = 3,

    /// <summary>Taken down here, but the content lives where it could not be removed automatically.</summary>
    NeedsManualRemoval = 4,
}
