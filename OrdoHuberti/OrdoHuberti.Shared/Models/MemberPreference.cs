namespace OrdoHuberti.Shared.Models;

public enum ContactChannel { Email = 1, Sms = 2, WhatsApp = 3, Signal = 4, Messenger = 5, Telegram = 6 }

public static class ContactChannels
{
    public static string Label(this ContactChannel c) => c switch
    {
        ContactChannel.Email => "E-mail",
        ContactChannel.Sms => "SMS",
        ContactChannel.WhatsApp => "WhatsApp",
        ContactChannel.Signal => "Signal",
        ContactChannel.Messenger => "Messenger",
        ContactChannel.Telegram => "Telegram",
        _ => c.ToString()
    };
}

/// <summary>
/// Osobní nastavení člena (komunikační preference a kontakty na komunikátory). Patří jednomu členovi v jedné honitbě;
/// nesynchronizuje se do mobilu. Sem se později doplní další osobní volby (vzhled, šablona dopisu, profilový obrázek).
/// </summary>
public class MemberPreference
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid MemberId { get; set; }

    public ContactChannel PreferredChannel { get; set; } = ContactChannel.Email;

    // Souhlas (opt-in): kanál smí spolek použít jen tehdy, když ho člen výslovně povolil.
    public bool AllowEmail { get; set; } = true;
    public bool AllowSms { get; set; }
    public bool AllowWhatsApp { get; set; }
    public bool AllowSignal { get; set; }
    public bool AllowMessenger { get; set; }

    /// <summary>Číslo v mezinárodním tvaru (+420…). Pokud je prázdné, použije se telefon člena.</summary>
    public string? WhatsAppNumber { get; set; }
    public string? SignalNumber { get; set; }
    /// <summary>Uživatelské jméno na Facebooku pro odkaz m.me/…</summary>
    public string? MessengerUser { get; set; }

    public bool AllowTelegram { get; set; }
    /// <summary>Telegram chat člena; vznikne, když člen otevře odkaz na bota a stiskne Start. Teprve pak lze zprávy odesílat přímo.</summary>
    public long? TelegramChatId { get; set; }
    public DateTime? TelegramLinkedAt { get; set; }
    /// <summary>Jednorázový kód v odkazu na bota (t.me/bot?start=kód); po spárování se maže.</summary>
    public string? TelegramLinkCode { get; set; }

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
