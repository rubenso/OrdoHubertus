namespace OrdoHuberti.Shared.Models;

/// <summary>Zahájená akce (hon, naháňka…). Dokud trvá, členové nemohou vypnout sdílení polohy. Nesynchronizuje se.</summary>
public class HuntSession
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public string Title { get; set; } = "";
    public Guid? StartedByMemberId { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime? EndedAt { get; set; }
}

/// <summary>Zahájená akce pro zobrazení; čas je v UTC.</summary>
public sealed record HuntSessionInfo(Guid Id, string Title, string? StartedBy, DateTime StartedAt);

/// <summary>Výsledek odeslání polohy.</summary>
public enum ShareOutcome
{
    Shared,
    /// <summary>Člen je dál za hranicí honitby, než dovolují pravidla; poloha se neuložila a sdílení se vypíná.</summary>
    OutsideBoundary,
}

/// <summary>Trasa jednoho člena s jeho barvou na mapě.</summary>
public sealed record MemberTrack(Guid MemberId, string Name, string Color, IReadOnlyList<TrackPoint> Points);

public static class LiveTracking
{
    /// <summary>Vzdálenost za hranicí honitby (m), od které se sdílení polohy samo vypne.</summary>
    public const double AutoOffMeters = 300;

    /// <summary>Nejdelší doba, po kterou zahájená akce drží sdílení zapnuté, i když ji nikdo neukončí.</summary>
    public static readonly TimeSpan SessionMaxAge = TimeSpan.FromHours(14);

    /// <summary>Sytější barvy dobře čitelné na mapě i leteckém snímku; modrá je vyhrazená pro vlastní trasu.</summary>
    private static readonly string[] Palette =
    {
        "#d81b60", "#8e24aa", "#e65100", "#00897b", "#6d4c41", "#c62828",
        "#ef6c00", "#00838f", "#7cb342", "#5e35b1", "#ad1457", "#455a64",
    };

    /// <summary>Stálá barva člena; stejný člen má vždy stejnou barvu na všech zařízeních.</summary>
    public static string ColorFor(Guid memberId)
    {
        var bytes = memberId.ToByteArray();
        var h = 17;
        foreach (var b in bytes) h = unchecked(h * 31 + b);
        return Palette[(int)((uint)h % (uint)Palette.Length)];
    }

    /// <summary>Světová strana, ve které leží cíl od výchozího bodu (8 směrů).</summary>
    public static string Compass(double fromLat, double fromLon, double toLat, double toLon)
    {
        var dLon = (toLon - fromLon) * Math.PI / 180;
        var lat1 = fromLat * Math.PI / 180;
        var lat2 = toLat * Math.PI / 180;
        var y = Math.Sin(dLon) * Math.Cos(lat2);
        var x = Math.Cos(lat1) * Math.Sin(lat2) - Math.Sin(lat1) * Math.Cos(lat2) * Math.Cos(dLon);
        var deg = (Math.Atan2(y, x) * 180 / Math.PI + 360) % 360;
        return new[] { "S", "SV", "V", "JV", "J", "JZ", "Z", "SZ" }[(int)Math.Round(deg / 45) % 8];
    }

    public static double DistanceMeters(double lat1, double lon1, double lat2, double lon2)
    {
        const double R = 6371000;
        var dLat = (lat2 - lat1) * Math.PI / 180;
        var dLon = (lon2 - lon1) * Math.PI / 180;
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(lat1 * Math.PI / 180) * Math.Cos(lat2 * Math.PI / 180) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * R * Math.Asin(Math.Min(1, Math.Sqrt(a)));
    }
}
