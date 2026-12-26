using System.Globalization;
using System.Security.Claims;
using System.Text;
using System.Text.RegularExpressions;
using OrdoHuberti.Shared.Models;

namespace OrdoHuberti.Shared.Services;

/// <summary>
/// Diana odpovídá na dotazy nad daty spolku (úlovky, plán odlovu, akce a účast, brigády).
/// Oprávnění se kontrolují stejně jako u stránek: kdo stránku nesmí vidět, nedozví se z ní údaje ani od Diany.
/// Vrací null, když dotaz není datový; pak rozhoduje pravidlový <see cref="DianaAssistant"/>.
/// </summary>
public sealed partial class DianaDataAnswers
{
    private static readonly CultureInfo Cs = OrdoTheme.Czech;

    private readonly IHarvestService _harvest;
    private readonly IGameCatalogService _catalog;
    private readonly IEventService _events;
    private readonly IMemberService _members;
    private readonly ICrudService<BrigadeEntry> _brigades;
    private readonly IServiceProvider _services;

    public DianaDataAnswers(IHarvestService harvest, IGameCatalogService catalog, IEventService events,
        IMemberService members, ICrudService<BrigadeEntry> brigades, IServiceProvider services)
    {
        _harvest = harvest;
        _catalog = catalog;
        _events = events;
        _members = members;
        _brigades = brigades;
        _services = services;
    }

    private static readonly (string[] Words, EventType Type)[] EventTypeWords =
    {
        (new[] { "nahank" }, EventType.Drive),
        (new[] { "brigad" }, EventType.Brigade),
        (new[] { "schuz" }, EventType.Meeting),
        (new[] { "zkousk" }, EventType.Exam),
        (new[] { "scitani" }, EventType.Census),
        (new[] { "ples" }, EventType.MyslivecSkyPles),
        (new[] { "posledni lec", "posledni lov" }, EventType.PosledniLec),
        (new[] { "spolecny lov", "spolecne lov" }, EventType.Hunt),
    };

    public async Task<DianaReply?> TryAnswerAsync(string? text, ClaimsPrincipal user, DateTime now, bool web = true)
    {
        var folded = DianaAssistant.Fold((text ?? "").Trim());
        if (folded.Length == 0 || DianaAssistant.AddWords.Any(w => DianaAssistant.ContainsWord(folded, DianaAssistant.Fold(w)))) return null;
        if (user.GetRole() is not { } role) return null;

        var asksCount = Has(folded, "kolik");

        if (IsRsvp(folded, out var rsvp)) return await RsvpAsync(folded, user, rsvp, now);

        // Pořadí je důležité: „plán odlovu“ i „úlovky“ jsou krátké dotazy a nesmí je zachytit obecnější pravidlo.
        if (IsPlanQuestion(folded)) return await PlanAsync(folded, role, now);
        if (Has(folded, "brigad") && (asksCount || Has(folded, "hodin") || Has(folded, "odpracov")))
            return web ? await BrigadesAsync(folded, user, role, now) : WebOnlyAnswer("Brigády");
        if (IsAttendanceQuestion(folded)) return await AttendanceAsync(folded, role, now);
        if (await TryMoreAsync(folded, user, role, now, web) is { } more) return more;
        if (IsNextEventQuestion(folded)) return await NextEventsAsync(folded, now);
        if (asksCount && (Has(folded, "ulov") || await MentionsSpeciesAsync(folded))) return await HarvestAsync(folded, user, role, now);
        return null;
    }

    private static bool Has(string folded, string word) => DianaAssistant.ContainsWord(folded, word);

    private static DianaReply Denied(string what, string who) =>
        new($"{what} vidí jen {who}. Pro vaši roli není dostupné.");

    private static DianaReply WebOnlyAnswer(string what) =>
        new($"{what} jsou jen ve webové aplikaci (v prohlížeči); v mobilní aplikaci nejsou data k dispozici.");

    // ---------------- úlovky ----------------

    private async Task<bool> MentionsSpeciesAsync(string folded) => Species(await _catalog.GetAsync(), folded).Count > 0;

    internal static List<string> Species(GameLookup game, string folded)
    {
        var found = new List<string>();
        foreach (var name in game.AllRows.Select(g => g.SpeciesName).Distinct(StringComparer.CurrentCultureIgnoreCase))
        {
            var word = DianaAssistant.Fold(name).Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            if (word is null || word.Length < 3) continue;
            var stem = word.Length <= 4 ? word : word[..Math.Max(3, word.Length - 2)];
            if (Regex.IsMatch(folded, @"(?<![a-z0-9])" + Regex.Escape(stem))) found.Add(name);
        }
        return found;
    }

    private static int YearOf(string folded, DateTime now)
    {
        var m = Regex.Match(folded, @"\b(20\d\d)\b");
        if (m.Success) return int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        return Has(folded, "loni") || Has(folded, "minuly") || Has(folded, "minule") ? now.Year - 1 : now.Year;
    }

    private async Task<DianaReply> HarvestAsync(string folded, ClaimsPrincipal user, MemberRole role, DateTime now)
    {
        if (!Policies.IsFullMember(role)) return Denied("Lovecký deník", "řádní členové (ne host, honec ani adept)");

        var year = YearOf(folded, now);
        var own = (Has(folded, "jsem") || Has(folded, "muj") || Has(folded, "moje") || Has(folded, "moji")) && user.GetMemberId() is not null;
        var game = await _catalog.GetAsync();
        var records = (await _harvest.GetRecordsAsync(year)).Where(r => !own || r.MemberId == user.GetMemberId()).ToList();
        var plan = await _harvest.GetPlanProgressAsync(year);
        var species = Species(game, folded);
        var scope = own ? "Vy jste" : "Spolek";

        if (species.Count == 0)
        {
            if (records.Count == 0)
                return Link($"V roce {year} {(own ? "nemáte" : "zatím nejsou")} v loveckém deníku žádné úlovky.", "ulovky", "Lovecký deník");
            var sb = new StringBuilder($"{scope} v roce {year} uloveno celkem {Pieces(records.Count)}:");
            foreach (var g in records.GroupBy(r => game.Species(r.GameId)).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).Take(10))
                sb.Append("\n• ").Append(g.Key).Append(": ").Append(Pieces(g.Count()));
            return Link(sb.ToString(), "ulovky", "Lovecký deník");
        }

        var lines = new List<string>();
        foreach (var name in species)
        {
            var count = records.Count(r => game.Species(r.GameId).Equals(name, StringComparison.CurrentCultureIgnoreCase));
            var line = $"{name}: {Pieces(count)}";
            var planned = plan.Where(p => p.Species.Equals(name, StringComparison.CurrentCultureIgnoreCase)).Sum(p => p.Planned);
            if (!own && planned > 0)
            {
                var done = plan.Where(p => p.Species.Equals(name, StringComparison.CurrentCultureIgnoreCase)).Sum(p => p.Done);
                line += $" z plánu {planned} (splněno {done}, zbývá {Math.Max(0, planned - done)})";
            }
            lines.Add(line);
        }
        return Link($"{(own ? "Vaše úlovky" : "Úlovky spolku")} v roce {year}:\n• " + string.Join("\n• ", lines), "ulovky", "Lovecký deník");
    }

    private async Task<DianaReply> PlanAsync(string folded, MemberRole role, DateTime now)
    {
        if (!Policies.IsFullMember(role)) return Denied("Plán odlovu", "řádní členové (ne host, honec ani adept)");
        var year = YearOf(folded, now);
        var rows = (await _harvest.GetPlanProgressAsync(year)).Where(p => p.Planned > 0).ToList();
        if (rows.Count == 0)
            return Link($"Na rok {year} zatím není zadaný žádný plán odlovu.", "ulovky", "Lovecký deník");

        var sb = new StringBuilder($"Plán odlovu {year}: splněno {rows.Sum(r => r.Done)} z {rows.Sum(r => r.Planned)} kusů.");
        foreach (var r in rows.Take(12))
            sb.Append("\n• ").Append(r.Species).Append(string.IsNullOrWhiteSpace(r.Category) ? "" : " – " + r.Category)
              .Append(": ").Append(r.Done).Append(" z ").Append(r.Planned).Append(" (").Append(r.Percent).Append(" %)");
        if (rows.Count > 12) sb.Append($"\n… a dalších {rows.Count - 12} řádků.");
        return Link(sb.ToString(), "ulovky", "Lovecký deník");
    }

    private static bool IsPlanQuestion(string f) =>
        Has(f, "plneni") || Has(f, "plnime") || Has(f, "plan odlovu") || Has(f, "plan lovu") || Has(f, "zbyva") && Has(f, "plan")
        || Has(f, "plan") && (Has(f, "jak") || Has(f, "stav") || Has(f, "kolik"));

    // ---------------- akce a účast ----------------

    private static bool IsNextEventQuestion(string f) =>
        (Has(f, "nejblizsi") || Has(f, "nasledujici") || Has(f, "dalsi") || Has(f, "pristi") || Has(f, "co nas ceka") || Has(f, "kdy je") || Has(f, "kdy bude"))
        && (Has(f, "akc") || Has(f, "nahank") || Has(f, "brigad") || Has(f, "schuz") || Has(f, "zkousk") || Has(f, "scitani") || Has(f, "ples") || Has(f, "lov") || Has(f, "pozvank"))
        || Has(f, "co nas ceka");

    private static bool IsAttendanceQuestion(string f) =>
        Has(f, "kdo") && (Has(f, "prijde") || Has(f, "prihlasen") || Has(f, "prihlasil") || Has(f, "potvrdil") || Has(f, "nepotvrdil") || Has(f, "neodpovedel") || Has(f, "jede") || Has(f, "pojede"))
        || Has(f, "ucast") && (Has(f, "kolik") || Has(f, "jak"))
        || Has(f, "kolik") && (Has(f, "lidi") || Has(f, "clenu")) && (Has(f, "prijde") || Has(f, "potvrdilo") || Has(f, "prihlaseno"));

    private static EventType? TypeFilter(string folded)
    {
        foreach (var (words, type) in EventTypeWords)
            if (words.Any(w => folded.Contains(w))) return type;
        return null;
    }

    private async Task<IReadOnlyList<HuntEvent>> UpcomingAsync(string folded, DateTime now)
    {
        var type = TypeFilter(folded);
        return (await _events.GetAllAsync())
            .Where(e => e.Start >= now && (type is null || e.Type == type))
            .OrderBy(e => e.Start).ToList();
    }

    private static string When(HuntEvent e) => e.Start.ToString("dddd d. M. yyyy 'v' H:mm", Cs);

    private async Task<DianaReply> NextEventsAsync(string folded, DateTime now)
    {
        var upcoming = await UpcomingAsync(folded, now);
        if (upcoming.Count == 0)
            return Link("Žádná nadcházející akce tohoto druhu zatím není naplánovaná.", "akce", "Akce a pozvánky");

        var first = upcoming[0];
        var sb = new StringBuilder($"Nejbližší akce: {first.Title} ({first.Type.Cz().ToLower(Cs)}), {When(first)}");
        if (!string.IsNullOrWhiteSpace(first.Location)) sb.Append(", sraz: ").Append(first.Location);
        sb.Append('.');
        var yes = first.Attendances.Count(a => a.Status == AttendanceStatus.Yes);
        if (yes > 0) sb.Append($" Zatím potvrdilo účast {yes}.");
        foreach (var e in upcoming.Skip(1).Take(3))
            sb.Append("\n• Poté: ").Append(e.Title).Append(", ").Append(e.Start.ToString("d. M. H:mm", Cs));
        return Link(sb.ToString(), "akce", "Akce a pozvánky");
    }

    private async Task<DianaReply> AttendanceAsync(string folded, MemberRole role, DateTime now)
    {
        var upcoming = await UpcomingAsync(folded, now);
        if (upcoming.Count == 0)
            return Link("Žádná nadcházející akce tohoto druhu zatím není naplánovaná.", "akce", "Akce a pozvánky");

        var e = upcoming[0];
        int Count(AttendanceStatus s) => e.Attendances.Count(a => a.Status == s);
        var sb = new StringBuilder($"{e.Title}, {When(e)}: přijde {Count(AttendanceStatus.Yes)}, možná {Count(AttendanceStatus.Maybe)}, nepřijde {Count(AttendanceStatus.No)}");
        if (e.Capacity is { } cap) sb.Append($" (kapacita {cap})");
        sb.Append('.');

        // Jména členů vidí jen výbor, stejně jako seznam členů.
        if (Policies.IsStaff(role))
        {
            var members = (await _members.GetAllAsync()).Where(m => m.Role != MemberRole.Guest).ToDictionary(m => m.Id);
            var yes = e.Attendances.Where(a => a.Status == AttendanceStatus.Yes && members.ContainsKey(a.MemberId)).Select(a => members[a.MemberId].DisplayName).Order().ToList();
            var answered = e.Attendances.Where(a => a.Status != AttendanceStatus.Pending).Select(a => a.MemberId).ToHashSet();
            var silent = members.Values.Where(m => !answered.Contains(m.Id)).Select(m => m.DisplayName).Order().ToList();
            if (yes.Count > 0) sb.Append("\nPřijdou: ").Append(string.Join(", ", yes)).Append('.');
            if (silent.Count > 0) sb.Append("\nNepotvrdili: ").Append(string.Join(", ", silent.Take(20))).Append(silent.Count > 20 ? $" a dalších {silent.Count - 20}." : ".");
        }
        else
        {
            sb.Append(" Jména účastníků vidí jen výbor.");
        }
        return Link(sb.ToString(), "akce", "Akce a pozvánky");
    }

    // ---------------- brigády ----------------

    private async Task<DianaReply> BrigadesAsync(string folded, ClaimsPrincipal user, MemberRole role, DateTime now)
    {
        if (!Policies.IsFullMember(role)) return Denied("Brigády", "řádní členové (ne host, honec ani adept)");

        var year = YearOf(folded, now);
        var entries = (await _brigades.GetAllAsync()).Where(b => b.Date.Year == year).ToList();
        var memberId = user.GetMemberId();
        var overall = Policies.IsStaff(role) && (Has(folded, "jsme") || Has(folded, "spolek") || Has(folded, "vsichni") || Has(folded, "celkem"));

        if (overall)
        {
            var total = entries.Sum(b => b.Hours);
            return Link($"Spolek má v roce {year} zapsáno {Hours(total)} brigádnických hodin ({entries.Count} záznamů).", "brigady", "Brigády");
        }

        if (memberId is null)
            return Link("Nejste propojen(a) s žádným členem spolku, takže vaše hodiny nemohu spočítat.", "brigady", "Brigády");

        var mine = entries.Where(b => b.MemberId == memberId).Sum(b => b.Hours);
        var message = $"V roce {year} máte zapsáno {Hours(mine)} brigádnických hodin.";
        var card = (await _members.GetAllAsync()).FirstOrDefault(m => m.Id == memberId)?.BrigadeHours;
        if (card is { } c && c > 0) message += $" V kartě člena je celkem uvedeno {Hours(c)} h.";
        return Link(message, "brigady", "Brigády");
    }

    // ---------------- společné ----------------

    private static DianaReply Link(string message, string path, string title) =>
        new(message, path, Go: false, LinkText: $"Otevřít: {title}");

    private static string Pieces(int n) => n switch
    {
        1 => "1 kus",
        >= 2 and <= 4 => $"{n} kusy",
        _ => $"{n} kusů",
    };

    private static string Hours(decimal h) => h.ToString("0.##", Cs);
}
