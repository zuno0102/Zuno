namespace Zuno.Domain.Enums;

// Stored values: append-only, never renumber.

/// <summary>How often a renewal comes round.</summary>
public enum RenewalRepeat : short
{
    Monthly = 1,

    Yearly = 2,

    /// <summary>Paid once; archived after it is renewed.</summary>
    Once = 3,
}
