namespace OrdoHuberti.Shared.Models;

/// <summary>České názvy pro zobrazení v UI. Přepsané názvy z číselníků v Administraci platí přednostně před výchozími.</summary>
public static class Labels
{
    private static volatile IReadOnlyDictionary<(string Kind, int Code), string> overrides = new Dictionary<(string Kind, int Code), string>();

    /// <summary>Nahradí přepsané názvy položek číselníků (volá se po načtení nebo uložení).</summary>
    public static void SetOverrides(IEnumerable<(string Kind, int Code, string Label)> items)
    {
        var map = new Dictionary<(string Kind, int Code), string>();
        foreach (var item in items) map[(item.Kind, item.Code)] = item.Label;
        overrides = map;
    }

    /// <summary>Výchozí názvy všech položek číselníků, které lze v Administraci přejmenovat.</summary>
    public static IEnumerable<(string Kind, int Code, string Label)> Defaults() =>
        Items<EventType>(DefaultEventType)
            .Concat(Items<AttendanceStatus>(DefaultAttendanceStatus))
            .Concat(Items<DocumentCategory>(DefaultDocumentCategory))
            .Concat(Items<LedgerKind>(DefaultLedgerKind))
            .Concat(Items<LedgerCategory>(DefaultLedgerCategory))
            .Concat(Items<FeedType>(DefaultFeedType))
            .Concat(Items<DamageStatus>(DefaultDamageStatus))
            .Concat(Items<CountType>(DefaultCountType))
            .Concat(Items<FoundCause>(DefaultFoundCause))
            .Concat(Items<PointType>(DefaultPointType));

    private static IEnumerable<(string Kind, int Code, string Label)> Items<T>(Func<T, string> label) where T : struct, Enum =>
        Enum.GetValues<T>().Select(v => (typeof(T).Name, Convert.ToInt32(v), label(v)));

    private static string Get<T>(T v, string fallback) where T : struct, Enum =>
        overrides.TryGetValue((typeof(T).Name, Convert.ToInt32(v)), out var label) ? label : fallback;

    public static string Cz(this MemberRole v) => v switch
    {
        MemberRole.Member => "Člen",
        MemberRole.Guest => "Host",
        MemberRole.Manager => "Hospodář",
        MemberRole.Chairman => "Předseda",
        MemberRole.Treasurer => "Pokladník",
        MemberRole.Admin => "Administrátor",
        MemberRole.Beater => "Honec",
        MemberRole.Candidate => "Adept",
        _ => v.ToString()
    };

    public static string Cz(this TrophyMedal v) => v switch
    {
        TrophyMedal.Bronze => "Bronzová",
        TrophyMedal.Silver => "Stříbrná",
        TrophyMedal.Gold => "Zlatá",
        _ => v.ToString()
    };

    public static string Cz(this GameOrigin v) => v switch
    {
        GameOrigin.Wild => "Divoká populace",
        GameOrigin.Aviary => "Voliérový chov",
        _ => v.ToString()
    };

    public static string Cz(this GameLegalStatus v) => v switch
    {
        GameLegalStatus.NotHuntable => "Zvěř (§ 2 písm. c) – běžně nelovená",
        GameLegalStatus.HuntableByManagement => "Zvěř (§ 2 písm. d) – obhospodařovaná lovem",
        GameLegalStatus.OtherAnimal => "Jiný volně žijící živočich",
        _ => "Neurčeno"
    };

    public static string Cz(this PlanGroupKind v) => v switch
    {
        PlanGroupKind.Sparkata => "Spárkatá",
        PlanGroupKind.Drobna => "Drobná",
        PlanGroupKind.Ostatni => "Ostatní",
        PlanGroupKind.Vzacna => "Vzácná / ohrožená",
        _ => "Neurčeno"
    };

    public static string Cz(this EventType v) => Get(v, DefaultEventType(v));

    private static string DefaultEventType(EventType v) => v switch
    {
        EventType.Hunt => "Lov",
        EventType.Drive => "Naháňka",
        EventType.Brigade => "Brigáda",
        EventType.Meeting => "Schůze",
        EventType.Exam => "Zkoušky",
        EventType.Census => "Sčítání zvěře",
        EventType.MyslivecSkyPles => "Myslivecký ples",
        EventType.PosledniLec => "Poslední leč",
        _ => v.ToString()
    };

    public static string Cz(this AttendanceStatus v) => Get(v, DefaultAttendanceStatus(v));

    private static string DefaultAttendanceStatus(AttendanceStatus v) => v switch
    {
        AttendanceStatus.Pending => "Bez odpovědi",
        AttendanceStatus.Yes => "Přijde",
        AttendanceStatus.No => "Nepřijde",
        AttendanceStatus.Maybe => "Možná",
        _ => v.ToString()
    };

    public static string Cz(this DocumentCategory v) => Get(v, DefaultDocumentCategory(v));

    private static string DefaultDocumentCategory(DocumentCategory v) => v switch
    {
        DocumentCategory.Statutes => "Stanovy a řády",
        DocumentCategory.Minutes => "Zápisy ze schůzí",
        DocumentCategory.Permit => "Povolení a rozhodnutí",
        DocumentCategory.Plan => "Plány a statistiky",
        DocumentCategory.Insurance => "Pojištění",
        _ => "Ostatní"
    };

    public static string Cz(this LedgerKind v) => Get(v, DefaultLedgerKind(v));

    private static string DefaultLedgerKind(LedgerKind v) => v == LedgerKind.Income ? "Příjem" : "Výdaj";

    public static string Cz(this LedgerCategory v) => Get(v, DefaultLedgerCategory(v));

    private static string DefaultLedgerCategory(LedgerCategory v) => v switch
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

    public static string Cz(this FeedType v) => Get(v, DefaultFeedType(v));

    private static string DefaultFeedType(FeedType v) => v switch
    {
        FeedType.Corn => "Kukuřice",
        FeedType.Hay => "Seno",
        FeedType.Pellets => "Granule",
        FeedType.Salt => "Sůl / liz",
        FeedType.Beet => "Krmná řepa",
        _ => "Jiné"
    };

    public static string Cz(this DamageStatus v) => Get(v, DefaultDamageStatus(v));

    private static string DefaultDamageStatus(DamageStatus v) => v switch
    {
        DamageStatus.New => "Nová",
        DamageStatus.Inspected => "Ohledána",
        DamageStatus.Settled => "Uhrazena",
        _ => "Zamítnuta"
    };

    public static string Cz(this CountType v) => Get(v, DefaultCountType(v));

    private static string DefaultCountType(CountType v) => v switch
    {
        CountType.Spring => "Jarní kmenový stav",
        CountType.Autumn => "Podzimní stav",
        _ => "Sčítání"
    };

    public static string Cz(this FoundCause v) => Get(v, DefaultFoundCause(v));

    private static string DefaultFoundCause(FoundCause v) => v switch
    {
        FoundCause.Traffic => "Doprava",
        FoundCause.Disease => "Nemoc",
        FoundCause.Predator => "Predátor",
        FoundCause.Weather => "Počasí",
        FoundCause.Unknown => "Neznámá",
        _ => "Jiná"
    };

    public static string Cz(this PointType v) => Get(v, DefaultPointType(v));

    public static string Cz(this ReservationPart v) => v switch
    {
        ReservationPart.Morning => "Ranní",
        ReservationPart.Evening => "Večerní",
        ReservationPart.AllDay => "Celý den",
        _ => v.ToString()
    };

    private static string DefaultPointType(PointType v) => v switch
    {
        PointType.HighSeat => "Posed",
        PointType.Feeder => "Krmelec",
        PointType.SaltLick => "Solnisko",
        PointType.GameField => "Políčko",
        _ => "Jiné"
    };

    /// <summary>Český popisek libovolného výčtu v seznamu (hodnoty bez popisku vrátí jako text).</summary>
    public static string CzLabel(Enum v) => v switch
    {
        MemberRole x => x.Cz(),
        EventType x => x.Cz(),
        AttendanceStatus x => x.Cz(),
        DocumentCategory x => x.Cz(),
        LedgerKind x => x.Cz(),
        LedgerCategory x => x.Cz(),
        FeedType x => x.Cz(),
        DamageStatus x => x.Cz(),
        CountType x => x.Cz(),
        FoundCause x => x.Cz(),
        PointType x => x.Cz(),
        ReservationPart x => x.Cz(),
        TrophyMedal x => x.Cz(),
        GameLegalStatus x => x.Cz(),
        PlanGroupKind x => x.Cz(),
        _ => v.ToString()
    };
}
