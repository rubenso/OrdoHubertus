namespace OrdoHuberti.Shared.Models;

// Další moduly hospodáře. Všechny entity patří spolku (TenantEntity), mažou se jen příznakem
// a mají časové razítko změny, takže je půjde později přidat do synchronizace s mobilem.

/// <summary>Nástěnka: oznámení spolku.</summary>
public class Announcement : TenantEntity
{
    public string Title { get; set; } = "";
    public string? Body { get; set; }
    public DateOnly PublishedOn { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public DateOnly? ExpiresOn { get; set; }
    public bool Pinned { get; set; }
    public Guid? AuthorMemberId { get; set; }
}

public enum DocumentCategory { Statutes, Minutes, Permit, Plan, Insurance, Other }

/// <summary>Dokument spolku. Zatím odkaz na soubor jinde; vlastní úložiště souborů se doplní později.</summary>
public class DocumentLink : TenantEntity
{
    public string Title { get; set; } = "";
    public DocumentCategory Category { get; set; }
    public string? Url { get; set; }
    public DateOnly? ValidTo { get; set; }
    public string? Note { get; set; }
}

/// <summary>Odpracovaná brigáda člena.</summary>
public class BrigadeEntry : TenantEntity
{
    public DateOnly Date { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public Guid? MemberId { get; set; }
    public decimal Hours { get; set; }
    public string? Description { get; set; }
    public Guid? EventId { get; set; }
}

public enum LedgerKind { Income, Expense }

public enum LedgerCategory { Fee, Lease, Feed, Equipment, Damage, Insurance, Event, Other }

/// <summary>Pokladní doklad: příjem nebo výdaj spolku.</summary>
public class LedgerEntry : TenantEntity
{
    public DateOnly Date { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public LedgerKind Kind { get; set; } = LedgerKind.Expense;
    public LedgerCategory Category { get; set; } = LedgerCategory.Other;
    public decimal Amount { get; set; }
    public Guid? MemberId { get; set; }
    public string? DocumentNumber { get; set; }
    public string? Description { get; set; }
}

public enum FeedType { Corn, Hay, Pellets, Salt, Beet, Other }

/// <summary>Přikrmování nebo solení na krmelci, solnisku či políčku.</summary>
public class FeedingRecord : TenantEntity
{
    public DateOnly Date { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public Guid? PointId { get; set; }
    public FeedType Feed { get; set; }
    public decimal QuantityKg { get; set; }
    public Guid? MemberId { get; set; }
    public string? Note { get; set; }
}

/// <summary>
/// Plomba k označení ulovené zvěře. Stav se neukládá: skladem (nikdo ji nemá), přidělená (má ji člen),
/// použitá (její číslo je u úlovku v lovecké deníku).
/// </summary>
public class GameTag : TenantEntity
{
    public string Number { get; set; } = "";

    /// <summary>Rok vydání plomby (myslivecký rok).</summary>
    public int Year { get; set; } = DateTime.Today.Year;

    /// <summary>Druh zvěře, pro který je plomba určena (volitelné, např. Srnec).</summary>
    public string? SpeciesName { get; set; }

    /// <summary>Člen, kterému je plomba přidělena.</summary>
    public Guid? MemberId { get; set; }

    public string? Note { get; set; }
}

public enum DamageStatus { New, Inspected, Settled, Rejected }

/// <summary>Škoda způsobená zvěří na pozemku (katastrální území a parcela umožní napojení na katastr).</summary>
public class DamageClaim : TenantEntity
{
    public DateOnly Date { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public string OwnerName { get; set; } = "";
    public string? CadastralArea { get; set; }
    public string? ParcelNumber { get; set; }
    public string? Crop { get; set; }
    /// <summary>Druh zvěře ze seznamu spolku (název druhu, bez kategorie).</summary>
    public string? SpeciesName { get; set; }
    public decimal? AreaHa { get; set; }
    public decimal? Amount { get; set; }
    public DamageStatus Status { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public string? Note { get; set; }
}

public enum CountType { Spring, Autumn, Census }

/// <summary>Zjištěný stav zvěře (jarní a podzimní kmenové stavy, sčítání).</summary>
public class GameCount : TenantEntity
{
    public int Year { get; set; } = DateTime.Today.Year;
    public CountType Type { get; set; }
    public Guid GameId { get; set; }
    public int Count { get; set; }
    public string? Method { get; set; }
    public string? Note { get; set; }
}

public enum FoundCause { Traffic, Disease, Predator, Weather, Unknown, Other }

/// <summary>Nález uhynulé zvěře (důležité např. při hlášení nákaz).</summary>
public class FoundGameRecord : TenantEntity
{
    public DateOnly Date { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public Guid GameId { get; set; }
    public FoundCause Cause { get; set; } = FoundCause.Unknown;
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public bool ReportedToVet { get; set; }
    public Guid? MemberId { get; set; }
    public string? Note { get; set; }
}

/// <summary>Povolenka k lovu pro hosta.</summary>
public class GuestPermit : TenantEntity
{
    public string GuestName { get; set; } = "";
    public string? GuestContact { get; set; }
    public DateOnly ValidFrom { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public DateOnly ValidTo { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public string? Scope { get; set; }
    public decimal Fee { get; set; }
    public bool Paid { get; set; }
    public Guid? IssuedByMemberId { get; set; }
    public string? Note { get; set; }
}

/// <summary>Záznam v knize návštěv honitby (host, spolupracovník, hořký kontrola).</summary>
public class VisitorEntry : TenantEntity
{
    public DateOnly Date { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public string VisitorName { get; set; } = "";
    public string? Contact { get; set; }
    public string? Purpose { get; set; }
    public string? Place { get; set; }
    /// <summary>Člen, který návštěvníka přijal nebo doprovázel.</summary>
    public Guid? HostMemberId { get; set; }
    public string? Note { get; set; }
}

/// <summary>Část dne, na kterou se zařízení rezervuje.</summary>
public enum ReservationPart { Morning = 1, Evening = 2, AllDay = 3 }

/// <summary>Rezervace zařízení honitby (posed, krmelec) na den a část dne; kolize stejného místa se hlídají při uložení.</summary>
public class PointReservation : TenantEntity
{
    public Guid PointId { get; set; }
    public DateOnly Date { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public ReservationPart Part { get; set; } = ReservationPart.Morning;
    public Guid? MemberId { get; set; }
    public string? Note { get; set; }

    public static bool Overlaps(ReservationPart a, ReservationPart b) => a == ReservationPart.AllDay || b == ReservationPart.AllDay || a == b;
}

/// <summary>Doba lovu druhu zvěře podle zákona o myslivosti. Seznam zadává hospodář. Všechny údaje o dni prázdné = bez doby lovu.</summary>
public class GameSeason : TenantEntity
{
    /// <summary>Skupina dle zákona (např. Sparkatá zvěř).</summary>
    public string Category { get; set; } = "";
    public string SpeciesName { get; set; } = "";
    /// <summary>Kategorie pohlaví nebo věku (např. srnec, laň, zvěř do 2 let věku).</summary>
    public string? AgeSexCategory { get; set; }
    /// <summary>Alternativní název kategorie (např. mládě), volitelný; ve výběrech má přednost před kategorií dle zákona.</summary>
    public string? ShortName { get; set; }
    /// <summary>Kategorie ve výběrech: alternativní název, je-li vyplněn, jinak kategorie dle zákona.</summary>
    public string CategoryText => !string.IsNullOrWhiteSpace(ShortName) ? ShortName.Trim() : AgeSexCategory?.Trim() ?? "";
    /// <summary>Název zvěře ve výběrech a přehledech (druh a kategorie; alternativní název má přednost).</summary>
    public string DisplayName => string.IsNullOrWhiteSpace(CategoryText) || CategoryText.Equals("všechny", StringComparison.OrdinalIgnoreCase)
        ? SpeciesName
        : $"{SpeciesName} – {CategoryText}";
    /// <summary>Název dle zákona, odvozený z druhu a kategorie.</summary>
    public string LawName => string.IsNullOrWhiteSpace(AgeSexCategory) || AgeSexCategory.Trim().Equals("všechny", StringComparison.OrdinalIgnoreCase)
        ? SpeciesName
        : AgeSexCategory.StartsWith("zvěř ", StringComparison.OrdinalIgnoreCase) || AgeSexCategory.StartsWith("zver ", StringComparison.OrdinalIgnoreCase)
            ? $"{SpeciesName} {AgeSexCategory[(AgeSexCategory.IndexOf(' ') + 1)..]}"
            : $"{SpeciesName} – {AgeSexCategory}";
    /// <summary>Doba lovu čitelně (např. 1. 5. – 31. 12.), bez údaje když není zadána.</summary>
    public string SeasonText => FromDay is null || FromMonth is null || ToDay is null || ToMonth is null
        ? "bez údaje"
        : $"{FromDay}. {FromMonth}. – {ToDay}. {ToMonth}.";
    public int? FromDay { get; set; }
    public int? FromMonth { get; set; }
    public int? ToDay { get; set; }
    public int? ToMonth { get; set; }
    public string? Note { get; set; }

    /// <summary>Doba lovu v seznamu Normovaná / Nenormovaná. Při zařazení se zkopíruje z Doby lovu a hospodář ji tam může upravit.</summary>
    public int? HuntFromDay { get; set; }
    public int? HuntFromMonth { get; set; }
    public int? HuntToDay { get; set; }
    public int? HuntToMonth { get; set; }
    public string? HuntNote { get; set; }

    public bool HasSeason => FromDay is not null && FromMonth is not null && ToDay is not null && ToMonth is not null;
    public bool HasHuntSeason => HuntFromDay is not null && HuntFromMonth is not null && HuntToDay is not null && HuntToMonth is not null;

    /// <summary>Doba lovu ze seznamu Normovaná / Nenormovaná čitelně.</summary>
    public string HuntSeasonText => !HasHuntSeason ? "bez údaje" : $"{HuntFromDay}. {HuntFromMonth}. – {HuntToDay}. {HuntToMonth}.";

    /// <summary>Zkopíruje dobu lovu a poznámku z Doby lovu do seznamu Normovaná / Nenormovaná.</summary>
    public void CopySeasonToHunt()
    {
        HuntFromDay = FromDay; HuntFromMonth = FromMonth; HuntToDay = ToDay; HuntToMonth = ToMonth; HuntNote = Note;
    }

    public void ClearHuntSeason()
    {
        HuntFromDay = HuntFromMonth = HuntToDay = HuntToMonth = null;
        HuntNote = null;
    }

    /// <summary>Poznámka v seznamu říká, že se v oboře loví celoročně (platí pro honitbu typu Obora).</summary>
    public bool IsYearRoundInEnclosure => HuntNote?.Contains("v oboře celoročně", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>Smí se zvěř k danému dni lovit? Řídí se dobou lovu ze seznamu Normovaná / Nenormovaná; v oboře platí „v oboře celoročně“ z poznámky; doba lovu může přecházet přes konec roku.</summary>
    public bool IsInSeason(DateOnly date, GroundType ground)
    {
        if (ground == GroundType.Enclosure && IsYearRoundInEnclosure) return true;
        if (HuntFromDay is not { } fd || HuntFromMonth is not { } fm || HuntToDay is not { } td || HuntToMonth is not { } tm) return false;
        var today = date.Month * 100 + date.Day;
        var from = fm * 100 + fd;
        var to = tm * 100 + td;
        return from <= to ? today >= from && today <= to : today >= from || today <= to;
    }

    /// <summary>Zvěř obhospodařovaná lovem: zařazení do seznamu Normovaná (zaškrtává se u řádku v Doby lovu).</summary>
    public bool IsNormovana { get; set; }
    /// <summary>Zvěř obhospodařovaná lovem: zařazení do seznamu Nenormovaná.</summary>
    public bool IsNenormovana { get; set; }

    /// <summary>Právní status druhu (zákon č. 449/2001 Sb., § 2). Nezávisí na skupině v UI ani na normování; nevyplněno = neurčeno.</summary>
    public GameLegalStatus LegalStatus { get; set; }
    /// <summary>Plánovací skupina pro tiskopisy (vyhláška č. 553/2004 Sb.); nevyplněno = neurčeno, nikdy se neodvozuje ze skupiny v UI.</summary>
    public PlanGroupKind PlanGroup { get; set; }
    /// <summary>Zvláštní ochrana nebo povolení k lovu; chráněný druh se tím nikdy nestává lovitelným.</summary>
    public bool IsProtected { get; set; }
    /// <summary>Místní pozorování: druh v honitbě působí škody (není to zákonné zařazení ani oprávnění k lovu).</summary>
    public bool CausesDamage { get; set; }
}

public enum GameLegalStatus { Unspecified = 0, NotHuntable = 1, HuntableByManagement = 2, OtherAnimal = 3 }

public enum PlanGroupKind { Unspecified = 0, Sparkata = 1, Drobna = 2, Ostatni = 3, Vzacna = 4 }

/// <summary>Skupiny zvěře v seznamu Doby lovu.</summary>
public static class GameGroups
{
    /// <summary>Jediná skupina, která se dělí podle pohlaví a věku.</summary>
    public const string Sparkata = "Spárkatá zvěř";
    /// <summary>Drobná zvěř srstnatá a pernatá; pohlaví se neliší, pokud mají stejnou dobu lovu.</summary>
    public const string Drobna = "Drobná zvěř";
    public const string Skodici = "Zvěř myslivosti škodící";

    public static readonly string[] All = [Sparkata, Drobna, Skodici];

    /// <summary>Název skupiny v UI. Uložená hodnota (Skodici) se nemění; „škodící zvěř“ není zákonná kategorie.</summary>
    public static string Label(string? group) => group == Skodici ? "Ostatní zvěř a predátoři" : group ?? "";

    /// <summary>Pořadí skupin; neznámé skupiny jdou nakonec.</summary>
    public static int Order(string? group)
    {
        var i = Array.IndexOf(All, group);
        return i < 0 ? All.Length : i;
    }
}

/// <summary>Položka číselníku Místa srazu: nabízí se v akci jako Sraz a hospodář ji spravuje v Administraci → Číselníky.</summary>
public class MeetingPlace : TenantEntity
{
    public string Name { get; set; } = "";

    /// <summary>Výchozí sraz nové akce; nastavuje se jen v Administraci, nikdy při zadání nového místa přímo v akci. Nejvýše jedno místo.</summary>
    public bool IsDefault { get; set; }
}

/// <summary>Leč (lovné místo): ohraničená plocha na mapě honitby s rozlohou a podílem druhů pozemků (součet 100 %).</summary>
public class Lec : TenantEntity
{
    public string Name { get; set; } = "";

    /// <summary>GeoJSON Polygon ([délka, šířka]) s obrysem lečí; vnější obrys je uzavřený.</summary>
    public string? PolygonGeoJson { get; set; }

    /// <summary>Rozloha v hektarech, spočtená z obrysu při uložení.</summary>
    public double AreaHa { get; set; }

    public double FieldPercent { get; set; }
    public double ForestPercent { get; set; }
    public double WaterPercent { get; set; }
    public double OtherPercent { get; set; } = 100;
}

/// <summary>Přepsaný název položky číselníku. Kind = název výčtu, Code = hodnota výčtu; bez záznamu platí výchozí název.</summary>
public class LookupLabel : TenantEntity
{
    public string Kind { get; set; } = "";
    public int Code { get; set; }
    public string Label { get; set; } = "";
}
