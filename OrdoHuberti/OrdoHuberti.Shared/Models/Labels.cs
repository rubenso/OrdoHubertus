namespace OrdoHuberti.Shared.Models;

/// <summary>České názvy pro zobrazení v UI.</summary>
public static class Labels
{
    public static string Cz(this MemberRole v) => v switch
    {
        MemberRole.Member => "Člen",
        MemberRole.Guest => "Host",
        MemberRole.Manager => "Hospodář",
        MemberRole.Chairman => "Předseda",
        MemberRole.Treasurer => "Pokladník",
        MemberRole.Admin => "Administrátor",
        _ => v.ToString()
    };

    public static string Cz(this EventType v) => v switch
    {
        EventType.Hunt => "Lov",
        EventType.Drive => "Naháňka",
        EventType.Brigade => "Brigáda",
        EventType.Meeting => "Schůze",
        EventType.Exam => "Zkoušky",
        EventType.Census => "Sčítání zvěře",
        _ => v.ToString()
    };

    public static string Cz(this AttendanceStatus v) => v switch
    {
        AttendanceStatus.Pending => "Bez odpovědi",
        AttendanceStatus.Yes => "Přijde",
        AttendanceStatus.No => "Nepřijde",
        AttendanceStatus.Maybe => "Možná",
        _ => v.ToString()
    };

    public static string Cz(this Species v) => v switch
    {
        Species.RoeDeer => "Srnčí",
        Species.WildBoar => "Prase divoké",
        Species.RedDeer => "Jelen evropský",
        Species.FallowDeer => "Daněk",
        Species.Mouflon => "Muflon",
        Species.Hare => "Zajíc",
        Species.Pheasant => "Bažant",
        Species.Fox => "Liška",
        _ => v.ToString()
    };

    public static string Cz(this Sex v) => v switch
    {
        Sex.Male => "samec",
        Sex.Female => "samice",
        _ => "neurčeno"
    };

    public static string Cz(this DocumentCategory v) => v switch
    {
        DocumentCategory.Statutes => "Stanovy a řády",
        DocumentCategory.Minutes => "Zápisy ze schůzí",
        DocumentCategory.Permit => "Povolení a rozhodnutí",
        DocumentCategory.Plan => "Plány a statistiky",
        DocumentCategory.Insurance => "Pojištění",
        _ => "Ostatní"
    };

    public static string Cz(this LedgerKind v) => v == LedgerKind.Income ? "Příjem" : "Výdaj";

    public static string Cz(this LedgerCategory v) => v switch
    {
        LedgerCategory.Fee => "Členské příspěvky",
        LedgerCategory.Lease => "Nájem a pachtovné",
        LedgerCategory.Feed => "Krmivo",
        LedgerCategory.Equipment => "Zařízení a vybavení",
        LedgerCategory.Damage => "Škody zvěří",
        LedgerCategory.Insurance => "Pojištění",
        LedgerCategory.Event => "Akce",
        _ => "Ostatní"
    };

    public static string Cz(this FeedType v) => v switch
    {
        FeedType.Corn => "Kukuřice",
        FeedType.Hay => "Seno",
        FeedType.Pellets => "Granule",
        FeedType.Salt => "Sůl / liz",
        FeedType.Beet => "Krmná řepa",
        _ => "Jiné"
    };

    public static string Cz(this DamageStatus v) => v switch
    {
        DamageStatus.New => "Nová",
        DamageStatus.Inspected => "Ohledána",
        DamageStatus.Settled => "Uhrazena",
        _ => "Zamítnuta"
    };

    public static string Cz(this CountType v) => v switch
    {
        CountType.Spring => "Jarní kmenový stav",
        CountType.Autumn => "Podzimní stav",
        _ => "Sčítání"
    };

    public static string Cz(this FoundCause v) => v switch
    {
        FoundCause.Traffic => "Doprava",
        FoundCause.Disease => "Nemoc",
        FoundCause.Predator => "Predátor",
        FoundCause.Weather => "Počasí",
        FoundCause.Unknown => "Neznámá",
        _ => "Jiná"
    };

    public static string Cz(this PointType v) => v switch
    {
        PointType.HighSeat => "Posed",
        PointType.Feeder => "Krmelec",
        PointType.SaltLick => "Solnisko",
        PointType.GameField => "Políčko",
        _ => "Jiné"
    };

    public static string Cz(this ManagedGameKind v) => v == ManagedGameKind.Normovana ? "Normovaná" : "Nenormovaná";

    /// <summary>Český popisek libovolného výčtu v seznamu (hodnoty bez popisku vrátí jako text).</summary>
    public static string CzLabel(Enum v) => v switch
    {
        MemberRole x => x.Cz(),
        EventType x => x.Cz(),
        AttendanceStatus x => x.Cz(),
        Species x => x.Cz(),
        Sex x => x.Cz(),
        DocumentCategory x => x.Cz(),
        LedgerKind x => x.Cz(),
        LedgerCategory x => x.Cz(),
        FeedType x => x.Cz(),
        DamageStatus x => x.Cz(),
        CountType x => x.Cz(),
        FoundCause x => x.Cz(),
        PointType x => x.Cz(),
        ManagedGameKind x => x.Cz(),
        _ => v.ToString()
    };
}
