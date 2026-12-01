namespace Zuno.Domain.Entities;

/// <summary>
/// One SMS sent, kept only to count. Every SMS costs money from the provider's wallet, so a day's
/// sends are capped: a wave of fake sign-ups stops at the cap instead of emptying the wallet.
/// </summary>
public class SmsSend
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public DateTimeOffset SentAt { get; set; }
}
