using Zuno.Rent.Domain.Common;

namespace Zuno.Rent.Domain.Entities;

/// <summary>
/// One mobile code sent, counted against the day's SMS limit. Holds no number and no code: only that
/// a message went, and when — all the limit needs.
/// </summary>
public class SmsSend : BaseEntity
{
    public DateTimeOffset SentAt { get; set; }
}
