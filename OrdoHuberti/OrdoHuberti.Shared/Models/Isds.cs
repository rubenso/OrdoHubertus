namespace OrdoHuberti.Shared.Models;

public enum IsdsEnvironment { Test = 1, Production = 2 }

/// <summary>Přístup honitby do datové schránky (ISDS). Heslo je uloženo jen zašifrované; nesynchronizuje se do mobilu.</summary>
public class IsdsAccount
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public IsdsEnvironment Environment { get; set; } = IsdsEnvironment.Production;
    public string Login { get; set; } = "";
    public string? ProtectedPassword { get; set; }
    public string? OwnBoxId { get; set; }
    public string? OwnBoxName { get; set; }
    public string? DefaultRecipientBoxId { get; set; }
    public string? DefaultRecipientName { get; set; }
    public DateTime? LastTestAt { get; set; }
    public bool? LastTestOk { get; set; }
    public string? LastTestMessage { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Záznam o zprávě odeslané z aplikace do datové schránky.</summary>
public class IsdsSentMessage
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public string MessageId { get; set; } = "";
    public string RecipientBoxId { get; set; } = "";
    public string? RecipientName { get; set; }
    public string Subject { get; set; } = "";
    public string? Attachments { get; set; }
    public Guid? SentByMemberId { get; set; }
    public string? SentByName { get; set; }
    public DateTime SentAt { get; set; } = DateTime.UtcNow;
    public IsdsEnvironment Environment { get; set; }
}

/// <summary>Zpráva ze seznamu přijatých nebo odeslaných datových zpráv.</summary>
public sealed record IsdsMessageInfo(string Id, string SenderBoxId, string Sender, string RecipientBoxId, string Recipient,
    string Annotation, int Status, DateTime? DeliveryTime, DateTime? AcceptanceTime);

/// <summary>Příloha datové zprávy.</summary>
public sealed record IsdsAttachment(string FileName, string MimeType, byte[] Content);

public static class IsdsLabels
{
    public static string Cz(this IsdsEnvironment e) => e == IsdsEnvironment.Test ? "Testovací (datovka-test.gov.cz)" : "Ostrá (datovka.gov.cz)";

    public static string StatusCz(int s) => s switch
    {
        1 => "Podaná",
        2 => "Opatřená časovým razítkem",
        3 => "Obsahuje virus",
        4 => "Dodaná",
        5 => "Doručená fikcí",
        6 => "Doručená přihlášením",
        7 => "Přečtená",
        8 => "Nedoručitelná",
        9 => "Obsah smazán",
        _ => "Neznámý stav"
    };
}
