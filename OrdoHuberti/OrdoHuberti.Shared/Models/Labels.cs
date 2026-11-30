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

    public static string Cz(this PointType v) => v switch
    {
        PointType.HighSeat => "Posed",
        PointType.Feeder => "Krmelec",
        PointType.SaltLick => "Solnisko",
        PointType.GameField => "Políčko",
        _ => "Jiné"
    };
}
