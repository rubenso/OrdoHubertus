namespace OrdoHuberti.Shared.Models;

public enum MessageStatus
{
    /// <summary>Odesláno aplikací (e-mail, Telegram).</summary>
    Sent = 1,
    /// <summary>Čeká na ruční odeslání odkazem (WhatsApp, Signal, Messenger, SMS).</summary>
    Manual = 2,
    /// <summary>Ruční odeslání potvrzeno odesílatelem.</summary>
    ManualDone = 3,
    Failed = 4,
    /// <summary>Člen nemá použitelný kontakt nebo kanál nepovolil.</summary>
    Skipped = 5
}

/// <summary>Záznam o jedné zprávě jednomu členovi (součást dávky hromadné zprávy). Obsah zprávy se neukládá, jen předmět.</summary>
public class MessageLog
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid BatchId { get; set; }
    public Guid SentByMemberId { get; set; }
    public Guid MemberId { get; set; }
    public ContactChannel Channel { get; set; }
    public MessageStatus Status { get; set; }
    public string? Subject { get; set; }
    public string? Detail { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
