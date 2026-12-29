namespace OrdoHuberti.Shared.Models;

public abstract class TenantEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }

    /// <summary>Čas poslední změny (UTC). Nastavuje se automaticky při ukládání; slouží k synchronizaci.</summary>
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Smazáno (záznam se kvůli synchronizaci jen označí).</summary>
    public bool IsDeleted { get; set; }
}

/// <summary>Spolek / sdružení. Aplikace je připravena na více spolků, aktivní je vždy jen jeden.</summary>
public class Tenant
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string? Ico { get; set; }

    /// <summary>Vypnutá honitba se nenabízí k přepnutí (domovská honitba uživatelů zůstává funkční).</summary>
    public bool IsEnabled { get; set; } = true;

    /// <summary>Přepnout do honitby smí jen ten, kdo v ní už je členem (podle e-mailu); člen se při přepnutí nezakládá.</summary>
    public bool MembersOnly { get; set; }

    /// <summary>Podle UpdatedAt se určuje výchozí honitba (nejstarší); změna přístupu ho proto nemění.</summary>
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public enum GroundPartyType { Individual = 1, Organization = 2 }

/// <summary>Typ honitby: volná honitba, nebo obora. V oboře platí doba lovu uvedená v poznámce (např. „v oboře celoročně“).</summary>
public enum GroundType { Free = 1, Enclosure = 2 }

public static class GroundTypeLabels
{
    public static string Cz(this GroundType t) => t == GroundType.Enclosure ? "Obora" : "Volná";
}

public class HuntingGround : TenantEntity
{
    public string Name { get; set; } = "";
    public GroundType Type { get; set; } = GroundType.Free;
    public string? Code { get; set; }
    /// <summary>Kód honitby v evidenci ÚHÚL.</summary>
    public string? UhulCode { get; set; }
    public string? Region { get; set; }
    public string? District { get; set; }
    public string? Note { get; set; }
    public decimal AreaHa { get; set; }
    public string? Municipality { get; set; }
    public GroundPartyType? HolderType { get; set; }
    public string? HolderName { get; set; }
    public string? HolderAddress { get; set; }
    public string? HolderIco { get; set; }
    public string? HolderContact { get; set; }
    public GroundPartyType? UserType { get; set; }
    public string? UserName { get; set; }
    public string? UserAddress { get; set; }
    public string? UserIco { get; set; }
    public string? UserContact { get; set; }
    public double? MapLatitude { get; set; }
    public double? MapLongitude { get; set; }
    public int? MapZoom { get; set; }
    public string? BoundaryGeoJson { get; set; }
}

public enum MemberRole { Member, Guest, Manager, Chairman, Treasurer, Admin, Beater, Candidate }

public class Member : TenantEntity
{
    public string FullName { get; set; } = "";
    public string? TitleBefore { get; set; }
    public string? TitleAfter { get; set; }

    /// <summary>Jméno s tituly: "Ing. Jan Novák, Ph.D.". Není ukládáno, FullName zůstává jménem bez titulů.</summary>
    public string DisplayName
    {
        get
        {
            var core = string.Join(' ', new[] { TitleBefore?.Trim(), FullName?.Trim() }.Where(s => !string.IsNullOrEmpty(s)));
            return string.IsNullOrWhiteSpace(TitleAfter) ? core : core.Length == 0 ? TitleAfter.Trim() : core + ", " + TitleAfter.Trim();
        }
    }

    public string? Email { get; set; }
    public string? Phone { get; set; }
    public MemberRole Role { get; set; } = MemberRole.Member;

    /// <summary>Příznak administrátora (zálohy, správa účtů) nezávislý na funkci v honitbě. Hospodář je administrátor vždy.</summary>
    public bool IsAdmin { get; set; }

    /// <summary>Člen loví (je lovec). Úplný člen, který neloví, vidí mapu jen pro čtení a nezapisuje úlovky; členský příspěvek platí dál.</summary>
    public bool Hunts { get; set; } = true;

    public string? FirearmLicenseNumber { get; set; }
    public DateOnly? FirearmLicenseValidTo { get; set; }
    public string? HuntingTicketNumber { get; set; }
    public DateOnly? HuntingTicketValidTo { get; set; }
    public bool FeePaid { get; set; }
    public decimal BrigadeHours { get; set; }
}

public enum EventType { Hunt, Drive, Brigade, Meeting, Exam, Census, MyslivecSkyPles, PosledniLec }

public enum AttendanceStatus { Pending, Yes, No, Maybe }

public class Attendance
{
    public Guid MemberId { get; set; }
    public AttendanceStatus Status { get; set; }

    /// <summary>Kdy byla účast naposledy změněna (UTC); při synchronizaci vyhrává novější změna.</summary>
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public class HuntEvent : TenantEntity
{
    public string Title { get; set; } = "";
    public EventType Type { get; set; }
    public DateTime Start { get; set; } = DateTime.Today.AddHours(8);
    /// <summary>Sraz (místo srazu účastníků).</summary>
    public string? Location { get; set; }
    public int? Capacity { get; set; }
    public string? Note { get; set; }
    public List<Attendance> Attendances { get; set; } = new();
}

public class HarvestPlanItem : TenantEntity
{
    public int Year { get; set; }

    /// <summary>Řádek seznamu zvěře spolku (GameSeason): druh a kategorie pohlaví nebo věku.</summary>
    public Guid GameId { get; set; }
    public int PlannedCount { get; set; }

    /// <summary>Id je odvozené z klíče položky, aby dvě zařízení nevytvořila duplicitní řádek plánu.</summary>
    public static Guid CreateId(Guid tenantId, int year, Guid gameId)
    {
        var bytes = System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes($"{tenantId:N}|{year}|{gameId:N}"));
        return new Guid(bytes.AsSpan(0, 16));
    }
}

public class HarvestRecord : TenantEntity
{
    public DateOnly Date { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public Guid GameId { get; set; }
    public Guid? MemberId { get; set; }
    public decimal? WeightKg { get; set; }
    public string? Place { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public string? Note { get; set; }

    /// <summary>Číslo plomby (označení ulovené zvěře). Plomba se považuje za použitou, dokud je u nesmazaného úlovku.</summary>
    public string? TagNumber { get; set; }

    /// <summary>Hodnocení trofeje: body CIC a medaile.</summary>
    public decimal? CicPoints { get; set; }
    public TrophyMedal? Medal { get; set; }

    /// <summary>Cena zvěřiny za kilogram (Kč).</summary>
    public decimal? PricePerKg { get; set; }

    /// <summary>Číslo protokolu z veterinárního vyšetření.</summary>
    public string? VetProtocolNumber { get; set; }

    /// <summary>Jméno prohlížitele zvěřiny.</summary>
    public string? Inspector { get; set; }

    /// <summary>Věková třída ulovenéhho samce spárkaté zvěře (1 až 3); u ostatní zvěře prázdné.</summary>
    public int? AgeClass { get; set; }

    /// <summary>Původ ulovené drobné zvěře (divoká populace, voliérový chov); prázdné = neuvedeno.</summary>
    public GameOrigin? Origin { get; set; }
}

/// <summary>Fotografie úlovku (zmenšený JPEG). Nesynchronizuje se běžnou synchronizací: mobil ji nahrává zvlášť.</summary>
public class HarvestPhoto : TenantEntity
{
    public Guid HarvestRecordId { get; set; }
    public string ContentType { get; set; } = "image/jpeg";
    public byte[] Data { get; set; } = Array.Empty<byte>();
    public DateTime TakenAt { get; set; } = DateTime.UtcNow;
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }

    public const int MaxPerRecord = 10;
    public const int MaxBytes = 6 * 1024 * 1024;
}

/// <summary>Stav nahlášení úlovku: čeká na rozhodnutí hospodáře, schváleno (vznikl záznam v loveckém deníku), zamítnuto.</summary>
public enum HarvestReportStatus { Pending = 0, Approved = 1, Rejected = 2 }

/// <summary>
/// Nahlášení úlovku od hosta, honce nebo adepta, kteří nesmějí zapisovat do loveckého deníku. Hospodář ho schválí
/// (vznikne úlovek v deníku na jméno nahlašovatele) nebo zamítne. Do plánu se počítá až schválený úlovek.
/// </summary>
public class HarvestReport : TenantEntity
{
    /// <summary>Nahlašovatel.</summary>
    public Guid? MemberId { get; set; }
    public DateOnly Date { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public Guid GameId { get; set; }
    public decimal? WeightKg { get; set; }
    public string? Place { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public string? Note { get; set; }
    public HarvestReportStatus Status { get; set; }

    /// <summary>Důvod zamítnutí nebo poznámka hospodáře.</summary>
    public string? DecisionNote { get; set; }
    public DateOnly? DecidedOn { get; set; }

    /// <summary>Úlovek v loveckém deníku, který vznikl schválením.</summary>
    public Guid? HarvestRecordId { get; set; }
}

public enum TrophyMedal { Bronze = 1, Silver = 2, Gold = 3 }

public enum GameOrigin { Wild = 1, Aviary = 2 }

public enum PointType { HighSeat, Feeder, SaltLick, GameField, Other }

public class PointOfInterest : TenantEntity
{
    public string Name { get; set; } = "";
    public PointType Type { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public string? Note { get; set; }
}

/// <summary>Řádek přehledu plnění odlovového plánu.</summary>
public record PlanProgress(Guid GameId, string Species, string Category, int Planned, int Done)
{
    public int Percent => Planned == 0 ? 0 : Math.Min(100, Done * 100 / Planned);
}
