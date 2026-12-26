using System.Security.Claims;
using System.Text;
using System.Text.RegularExpressions;
using OrdoHuberti.Shared.Models;

namespace OrdoHuberti.Shared.Services;

// Další dotazy nad daty (doby lovu, plomby, krmení, úhyn, škody, pokladna, povolenky, rezervace, kniha návštěv,
// nástěnka, stavy zvěře, členové) a potvrzení účasti na akci. Oprávnění odpovídají stránkám, ze kterých data pocházejí.
public sealed partial class DianaDataAnswers
{
    private const string FullMembers = "řádní členové (ne host, honec ani adept)";
    private const string Committee = "členové výboru (hospodář, předseda, pokladník a administrátor)";

    private static readonly string[] FeatheredPrefixes =
        { "Bažant", "Orebice", "Krocan", "Perlička", "Holub", "Hrdlička", "Straka", "Vrána", "Koroptev", "Tetřev", "Jeřábek" };

    private ICrudService<T>? Crud<T>() where T : TenantEntity => _services.GetService(typeof(ICrudService<T>)) as ICrudService<T>;

    private async Task<List<T>> AllAsync<T>() where T : TenantEntity =>
        Crud<T>() is { } crud ? (await crud.GetAllAsync()).Where(x => !x.IsDeleted).ToList() : new List<T>();

    private async Task<IReadOnlyList<PointOfInterest>> PointsAsync() =>
        _services.GetService(typeof(IGroundService)) is IGroundService g ? await g.GetPointsAsync() : Array.Empty<PointOfInterest>();

    private static bool Own(string f) => Regex.IsMatch(f, @"\b(mi|muj|moje|moji|mam|me|mne)\b");

    private static bool Any(string f, params string[] words) => words.Any(w => Has(f, w));

    private static string Date(DateOnly d) => d.ToString("d. M. yyyy", Cs);

    private async Task<DianaReply?> TryMoreAsync(string f, ClaimsPrincipal user, MemberRole role, DateTime now, bool web)
    {
        var today = DateOnly.FromDateTime(now);
        var year = YearOf(f, now);

        if (IsSeasonQuestion(f)) return await SeasonAsync(f, role, now);

        if (Has(f, "plomb") && Any(f, "kolik", "volne", "zbyva", "zbylo", "moje", "moji", "mam", "nepouzit", "skladem", "pridelen"))
            return !web ? WebOnlyAnswer("Plomby") : !Policies.IsFullMember(role) ? Denied("Plomby", FullMembers) : await TagsAsync(f, user, year);

        if (Any(f, "krmen", "solen", "nakrmil", "krmil", "nasolil") && Any(f, "kolik", "posledni", "naposledy", "kdy", "celkem", "kg"))
            return !web ? WebOnlyAnswer("Krmení") : !Policies.IsFullMember(role) ? Denied("Krmení", FullMembers) : await FeedingAsync(f, year);

        if (Any(f, "uhyn", "uhynul", "nalez", "nalezen", "padl", "padla") && Any(f, "kolik", "posledni", "celkem", "jake", "kdy"))
            return !web ? WebOnlyAnswer("Úhyn zvěře") : !Policies.IsFullMember(role) ? Denied("Úhyn zvěře", FullMembers) : await FoundAsync(year);

        if (Has(f, "skod") && Any(f, "kolik", "otevren", "nevyrizen", "nevyresen", "celkem", "vyse", "neuzavren", "aktualn", "jake"))
            return !web ? WebOnlyAnswer("Škody zvěří") : !Policies.IsFullMember(role) ? Denied("Škody zvěří", FullMembers) : await DamagesAsync(year);

        if (IsLedgerQuestion(f))
            return !web ? WebOnlyAnswer("Pokladna") : !Policies.IsStaff(role) ? Denied("Pokladnu", Committee) : await LedgerAsync(year);

        if (Any(f, "prispevk", "neplati", "nezaplatil", "nezaplatili", "dluzi", "dluzni", "nezaplaceno") && Any(f, "kdo", "kolik", "jaci", "ktery", "ktera", "seznam"))
            return !Policies.IsStaff(role) ? Denied("Členské příspěvky", Committee) : await FeesAsync();

        if (Has(f, "povolenk") && Any(f, "platn", "aktivn", "kolik", "dnes", "kdo", "jake", "nezaplacen", "neplacen"))
            return !web ? WebOnlyAnswer("Povolenky hostů") : !Policies.IsStaff(role) ? Denied("Povolenky hostů", Committee) : await PermitsAsync(today);

        if (Has(f, "rezerv") && Any(f, "dnes", "zitra", "moje", "moji", "mam", "kolik", "kdo", "jake", "nejblizsi", "aktualn"))
            return !web ? WebOnlyAnswer("Rezervace zařízení") : !Policies.IsFullMember(role) ? Denied("Rezervace zařízení", FullMembers) : await ReservationsAsync(f, user, role, today);

        if ((Has(f, "navstev") || Has(f, "kniha")) && Any(f, "kdo", "kolik", "dnes", "posledni", "nedavno", "jaci", "naposledy"))
            return !web ? WebOnlyAnswer("Kniha návštěv") : !Policies.IsFullMember(role) ? Denied("Knihu návštěv", FullMembers) : await VisitorsAsync(today);

        if (Has(f, "nastenk") && Any(f, "co", "jake", "nove", "aktualn", "posledni", "oznameni"))
            return !web ? WebOnlyAnswer("Nástěnka") : await BoardAsync(today);

        if (IsCountsQuestion(f, species: await SpeciesInAsync(f)))
            return !web ? WebOnlyAnswer("Stavy zvěře") : !Policies.IsFullMember(role) ? Denied("Stavy zvěře", FullMembers) : await CountsAsync(f, year);

        if (IsLicenseQuestion(f))
            return await LicensesAsync(f, user, role, today);

        if (Any(f, "clenu", "clenove", "clenku") && Has(f, "kolik"))
            return !Policies.IsStaff(role) ? Denied("Seznam členů", Committee) : await MemberCountsAsync();

        if (Any(f, "posed", "posedu", "krmelec", "krmelcu", "krmelce", "slanisk", "slanisek") || Has(f, "bod zajmu") || Has(f, "body zajmu"))
            if (Has(f, "kolik")) return !Policies.IsFullMember(role) ? Denied("Body zájmu", FullMembers) : await PointCountsAsync();

        if (Has(f, "dokument") && Any(f, "plati", "vyprsi", "konci", "kolik", "propadl"))
            return !web ? WebOnlyAnswer("Dokumenty") : !Policies.IsFullMember(role) ? Denied("Dokumenty", FullMembers) : await DocumentsAsync(today);

        return null;
    }

    private async Task<List<string>> SpeciesInAsync(string f) => Species(await _catalog.GetAsync(), f);

    // ---------------- potvrzení účasti ----------------

    private static bool IsRsvp(string f, out AttendanceStatus status)
    {
        status = AttendanceStatus.Pending;
        if (f.Contains('?') || Has(f, "kdo") || Has(f, "kolik") || Has(f, "kdy") || Has(f, "jak ")) return false;

        if (Any(f, "neprijdu", "neprijedu", "nepridu", "nepujdu", "nezucastnim", "omluv me", "omluvte me", "odhlas me", "odhlasit me", "nemuzu prijit", "nemohu prijit", "nemuzu prijet", "nemohu prijet", "nejdu na"))
        {
            status = AttendanceStatus.No;
            return true;
        }

        var verb = Any(f, "prijdu", "prijit", "prijedu", "jdu", "zucastnim", "pojedu", "pujdu");
        if (verb && Any(f, "mozna", "nevim jestli") || Has(f, "muze byt") && verb)
        {
            status = AttendanceStatus.Maybe;
            return true;
        }

        if (Any(f, "prijdu", "prijedu", "zucastnim se", "jdu na", "pojedu", "pujdu", "prihlas me", "prihlasit me", "potvrd ucast", "potvrdit ucast", "potvrzuji ucast", "budu tam", "budu na"))
        {
            status = AttendanceStatus.Yes;
            return true;
        }
        return false;
    }

    private async Task<DianaReply> RsvpAsync(string f, ClaimsPrincipal user, AttendanceStatus status, DateTime now)
    {
        if (user.GetMemberId() is not { } memberId)
            return new DianaReply("Nejste propojen(a) s žádným členem spolku, takže vaši účast nemohu zapsat.");

        var upcoming = await UpcomingAsync(f, now);
        if (upcoming.Count == 0)
            return Link("Žádná nadcházející akce tohoto druhu zatím není naplánovaná, není co potvrdit.", "akce", "Akce a pozvánky");

        var e = upcoming[0];
        var current = e.Attendances.FirstOrDefault(a => a.MemberId == memberId)?.Status;
        await _events.SetAttendanceAsync(e.Id, memberId, status);

        var text = status switch
        {
            AttendanceStatus.Yes => "přijdete",
            AttendanceStatus.No => "nepřijdete",
            _ => "možná přijdete",
        };
        var message = $"Zapsala jsem, že {text}: {e.Title}, {When(e)}.";
        if (e.Capacity is { } cap && status == AttendanceStatus.Yes && current != AttendanceStatus.Yes
            && e.Attendances.Count(a => a.Status == AttendanceStatus.Yes && a.MemberId != memberId) >= cap)
            message += $" Pozor, kapacita {cap} je už naplněná.";
        message += " Změnit to můžete kdykoli, i na stránce Akce.";
        return Link(message, "akce", "Akce a pozvánky");
    }

    // ---------------- doby lovu ----------------

    private static bool IsSeasonQuestion(string f)
    {
        var topic = Any(f, "lovit", "ulovit", "lovna", "lovne") || Has(f, "doba lovu") || Has(f, "doby lovu") || Has(f, "lovci doba");
        if (!topic || IsPlanQuestion(f) || Has(f, "kolik") || Any(f, "kdo", "plan")) return false;
        return Any(f, "smim", "smi", "kdy", "dnes", "zitra", "co", "jaka", "jake", "lze", "muzu");
    }

    private async Task<DianaReply> SeasonAsync(string f, MemberRole role, DateTime now)
    {
        if (!Policies.IsFullMember(role)) return Denied("Doby lovu", FullMembers);

        var lookup = await _catalog.GetAsync();
        var date = DateOnly.FromDateTime(Has(f, "zitra") ? now.AddDays(1) : now);
        var ground = _services.GetService(typeof(IGroundService)) is IGroundService g ? (await g.GetGroundAsync())?.Type ?? GroundType.Free : GroundType.Free;
        var dayText = date == DateOnly.FromDateTime(now) ? "dnes" : "zítra";
        var found = Species(lookup, f).Take(3).ToList();

        var sb = new StringBuilder();
        if (found.Count == 0)
        {
            if (!(Any(f, "dnes", "zitra", "smim", "smi", "co")))
                return Link("Doby lovu jsou v Administraci → Doby lovu. Zeptejte se třeba „kdy se smí lovit srnec?“ nebo „co dnes smím lovit?“.", "", "Přehled");

            var list = lookup.Selectable
                .Where(r => !(r.Category == GameGroups.Drobna && FeatheredPrefixes.Any(p => r.SpeciesName.StartsWith(p, StringComparison.OrdinalIgnoreCase))))
                .Where(r => r.IsInSeason(date, ground))
                .GroupBy(r => r.SpeciesName)
                .Select(grp => grp.Key + (grp.Select(x => x.CategoryText).Where(c => c.Length > 0 && !c.Equals("všechny", StringComparison.OrdinalIgnoreCase)).Distinct().ToList() is { Count: > 0 } cats ? " (" + string.Join(", ", cats) + ")" : ""))
                .ToList();
            sb.Append(list.Count == 0
                ? $"Podle seznamu Normovaná / Nenormovaná se {dayText} ({Date(date)}) nesmí lovit žádná zvěř."
                : $"Podle seznamu Normovaná / Nenormovaná ({Date(date)}) {(dayText == "dnes" ? "dnes" : "zítra")} lze lovit:\n• " + string.Join("\n• ", list));
            sb.Append("\nPernatá drobná zvěř se loví na společných honech a není zde uvedena.");
        }
        else
        {
            foreach (var name in found)
            {
                var chosen = lookup.Selectable.Where(r => r.SpeciesName.Equals(name, StringComparison.CurrentCultureIgnoreCase)).ToList();
                if (chosen.Count == 0)
                {
                    var law = lookup.AllRows.Where(r => r.SpeciesName.Equals(name, StringComparison.CurrentCultureIgnoreCase) && r.HasSeason).Take(4).ToList();
                    sb.Append(sb.Length > 0 ? "\n" : "").Append($"{name} zatím není zařazen(a) do seznamu Normovaná / Nenormovaná, takže pro honitbu nemá doby lovu.");
                    foreach (var r in law) sb.Append($"\n• podle zákona {r.DisplayName}: {r.SeasonText}");
                    continue;
                }
                sb.Append(sb.Length > 0 ? "\n" : "").Append(name).Append(":");
                foreach (var r in chosen.Take(8))
                    sb.Append($"\n• {r.DisplayName}: {r.HuntSeasonText}, {dayText} {(r.IsInSeason(date, ground) ? "lze lovit" : "nelze lovit")}");
            }
        }
        sb.Append("\nOrientační přehled podle seznamu spolku; platí zákon, rozhodnutí OSSM a plán lovu.");
        return Link(sb.ToString(), "", "Přehled");
    }

    // ---------------- plomby ----------------

    private async Task<DianaReply> TagsAsync(string f, ClaimsPrincipal user, int year)
    {
        var tags = (await AllAsync<GameTag>()).Where(t => t.Year == year).ToList();
        if (tags.Count == 0) return Link($"Na rok {year} nejsou evidované žádné plomby.", "plomby", "Přehled plomb");

        var used = (await _harvest.GetTaggedRecordsAsync()).Select(r => r.TagNumber?.Trim()).Where(n => !string.IsNullOrEmpty(n)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        bool Used(GameTag t) => used.Contains(t.Number.Trim());
        var memberId = user.GetMemberId();

        if (Own(f) && memberId is not null)
        {
            var mine = tags.Where(t => t.MemberId == memberId).ToList();
            var free = mine.Where(t => !Used(t)).OrderBy(t => t.Number).ToList();
            var text = mine.Count == 0
                ? $"V roce {year} nemáte přidělenou žádnou plombu."
                : $"V roce {year} máte přiděleno plomb: {mine.Count}, použito {mine.Count - free.Count}, nepoužito {free.Count}" +
                  (free.Count > 0 ? ": " + string.Join(", ", free.Take(15).Select(t => t.Number + (string.IsNullOrWhiteSpace(t.SpeciesName) ? "" : " (" + t.SpeciesName + ")"))) + (free.Count > 15 ? "…" : "") : "") + ".";
            return Link(text, "plomby", "Přehled plomb");
        }

        var usedCount = tags.Count(Used);
        var stock = tags.Count(t => t.MemberId is null && !Used(t));
        var assigned = tags.Count(t => t.MemberId is not null && !Used(t));
        return Link($"Plomby {year}: celkem {tags.Count}, použito {usedCount}, přiděleno členům (nepoužito) {assigned}, skladem {stock}.", "plomby", "Přehled plomb");
    }

    // ---------------- krmení, úhyn, škody ----------------

    private async Task<DianaReply> FeedingAsync(string f, int year)
    {
        var all = await AllAsync<FeedingRecord>();
        var rows = all.Where(r => r.Date.Year == year).ToList();
        if (all.Count == 0) return Link("Zatím není zapsané žádné krmení ani solení.", "krmeni", "Krmení a solení");

        var points = (await PointsAsync()).ToDictionary(p => p.Id, p => p.Name);
        var last = all.OrderByDescending(r => r.Date).First();
        var lastText = $"Naposledy: {Date(last.Date)}, {last.Feed.Cz().ToLower(Cs)} {last.QuantityKg:0.##} kg" +
                       (last.PointId is { } pid && points.TryGetValue(pid, out var pn) ? $", {pn}" : "") + ".";
        if (Any(f, "posledni", "naposledy", "kdy") && !Has(f, "kolik")) return Link(lastText, "krmeni", "Krmení a solení");

        var sb = new StringBuilder($"V roce {year} je zapsáno {rows.Count} krmení a solení, celkem {rows.Sum(r => r.QuantityKg):0.##} kg.");
        foreach (var g in rows.GroupBy(r => r.Feed).OrderByDescending(g => g.Sum(r => r.QuantityKg)))
            sb.Append($"\n• {g.Key.Cz()}: {g.Sum(r => r.QuantityKg):0.##} kg");
        sb.Append('\n').Append(lastText);
        return Link(sb.ToString(), "krmeni", "Krmení a solení");
    }

    private async Task<DianaReply> FoundAsync(int year)
    {
        var rows = (await AllAsync<FoundGameRecord>()).Where(r => r.Date.Year == year).ToList();
        if (rows.Count == 0) return Link($"V roce {year} není zapsaná žádná uhynulá zvěř.", "uhyn", "Uhynulá zvěř");

        var game = await _catalog.GetAsync();
        var sb = new StringBuilder($"V roce {year} je zapsáno {rows.Count} nálezů uhynulé zvěře.");
        foreach (var g in rows.GroupBy(r => game.Species(r.GameId)).OrderByDescending(g => g.Count()).Take(8))
            sb.Append($"\n• {g.Key}: {g.Count()}");
        sb.Append("\nPříčiny: ").Append(string.Join(", ", rows.GroupBy(r => r.Cause).OrderByDescending(g => g.Count()).Select(g => $"{g.Key.Cz().ToLower(Cs)} {g.Count()}"))).Append('.');
        var unreported = rows.Count(r => !r.ReportedToVet);
        if (unreported > 0) sb.Append($" Veterináři zatím nehlášeno: {unreported}.");
        return Link(sb.ToString(), "uhyn", "Uhynulá zvěř");
    }

    private async Task<DianaReply> DamagesAsync(int year)
    {
        var all = await AllAsync<DamageClaim>();
        var open = all.Where(d => d.Status is DamageStatus.New or DamageStatus.Inspected).ToList();
        if (all.Count == 0) return Link("Zatím není evidovaná žádná škoda zvěří.", "skody", "Škody zvěří");

        var thisYear = all.Where(d => d.Date.Year == year).ToList();
        var sb = new StringBuilder($"Otevřených škod (nové nebo prohlédnuté): {open.Count}, v částce {open.Sum(d => d.Amount ?? 0):N0} Kč.");
        sb.Append($"\nV roce {year} je evidováno {thisYear.Count} škod, celkem {thisYear.Sum(d => d.Amount ?? 0):N0} Kč.");
        foreach (var g in thisYear.GroupBy(d => d.Status).OrderBy(g => g.Key))
            sb.Append($"\n• {g.Key.Cz()}: {g.Count()}");
        return Link(sb.ToString().Replace('\u00A0', ' '), "skody", "Škody zvěří");
    }

    // ---------------- pokladna, příspěvky, povolenky ----------------

    private static bool IsLedgerQuestion(string f) =>
        (Any(f, "pokladn", "pokladne", "zustatek", "prijmy", "vydaje", "penez", "financ", "ucet") || Has(f, "kolik mame"))
        && Any(f, "kolik", "stav", "zustatek", "zbylo", "celkem", "mame", "jsou")
        && !Any(f, "plomb", "ulov", "clenu");

    private async Task<DianaReply> LedgerAsync(int year)
    {
        var all = await AllAsync<LedgerEntry>();
        if (all.Count == 0) return Link("V pokladně zatím nejsou žádné zápisy.", "pokladna", "Pokladna");

        decimal Sum(IEnumerable<LedgerEntry> e, LedgerKind k) => e.Where(x => x.Kind == k).Sum(x => x.Amount);
        var thisYear = all.Where(e => e.Date.Year == year).ToList();
        var income = Sum(thisYear, LedgerKind.Income);
        var expense = Sum(thisYear, LedgerKind.Expense);
        var balance = Sum(all, LedgerKind.Income) - Sum(all, LedgerKind.Expense);
        var text = $"Pokladna: celkový zůstatek ze všech zápisů {balance:N0} Kč. V roce {year} příjmy {income:N0} Kč, výdaje {expense:N0} Kč, rozdíl {income - expense:N0} Kč.";
        return Link(text.Replace('\u00A0', ' '), "pokladna", "Pokladna");
    }

    private async Task<DianaReply> FeesAsync()
    {
        var unpaid = (await _members.GetAllAsync()).Where(m => !m.IsDeleted && Policies.PaysFee(m.Role) && !m.FeePaid).OrderBy(m => m.FullName).ToList();
        if (unpaid.Count == 0) return Link("Všichni členové platící příspěvek ho mají zaplacený.", "clenove", "Členové");
        var text = $"Členský příspěvek nemá zaplacený: {unpaid.Count}. " + string.Join(", ", unpaid.Take(25).Select(m => m.DisplayName)) + (unpaid.Count > 25 ? $" a dalších {unpaid.Count - 25}." : ".");
        return Link(text, "clenove", "Členové");
    }

    private async Task<DianaReply> PermitsAsync(DateOnly today)
    {
        var all = await AllAsync<GuestPermit>();
        var active = all.Where(p => p.ValidFrom <= today && p.ValidTo >= today).OrderBy(p => p.ValidTo).ToList();
        if (all.Count == 0) return Link("Zatím nejsou vystavené žádné povolenky hostů.", "povolenky", "Povolenky hostů");

        var sb = new StringBuilder(active.Count == 0 ? "Dnes není platná žádná povolenka hosta." : $"Dnes platných povolenek hostů: {active.Count}.");
        foreach (var p in active.Take(10))
            sb.Append($"\n• {p.GuestName}, do {Date(p.ValidTo)}{(p.Paid ? "" : ", nezaplaceno")}");
        var unpaid = all.Count(p => !p.Paid);
        if (unpaid > 0) sb.Append($"\nNezaplacených povolenek celkem: {unpaid}.");
        return Link(sb.ToString(), "povolenky", "Povolenky hostů");
    }

    // ---------------- rezervace, kniha návštěv, nástěnka ----------------

    private async Task<DianaReply> ReservationsAsync(string f, ClaimsPrincipal user, MemberRole role, DateOnly today)
    {
        var all = await AllAsync<PointReservation>();
        var points = (await PointsAsync()).ToDictionary(p => p.Id, p => p.Name);
        var memberId = user.GetMemberId();
        var names = Policies.IsStaff(role) ? (await _members.GetAllAsync()).ToDictionary(m => m.Id, m => m.DisplayName) : new Dictionary<Guid, string>();

        string Line(PointReservation r) =>
            $"{Date(r.Date)}, {r.Part.Cz().ToLower(Cs)}: {(points.TryGetValue(r.PointId, out var n) ? n : "zařízení")}" +
            (r.MemberId == memberId ? " (vy)" : r.MemberId is { } id && names.TryGetValue(id, out var who) ? $" ({who})" : "");

        List<PointReservation> rows;
        string title;
        if (Own(f) && memberId is not null)
        {
            rows = all.Where(r => r.MemberId == memberId && r.Date >= today).OrderBy(r => r.Date).ThenBy(r => r.Part).ToList();
            title = rows.Count == 0 ? "Nemáte žádnou nadcházející rezervaci." : $"Vaše nadcházející rezervace ({rows.Count}):";
        }
        else if (Any(f, "dnes", "zitra"))
        {
            var day = Has(f, "zitra") ? today.AddDays(1) : today;
            rows = all.Where(r => r.Date == day).OrderBy(r => r.Part).ToList();
            title = rows.Count == 0 ? $"Na {Date(day)} není nic zarezervováno." : $"Rezervace na {Date(day)} ({rows.Count}):";
        }
        else
        {
            rows = all.Where(r => r.Date >= today && r.Date <= today.AddDays(7)).OrderBy(r => r.Date).ThenBy(r => r.Part).ToList();
            title = rows.Count == 0 ? "Na příštích 7 dní není nic zarezervováno." : $"Rezervace na příštích 7 dní ({rows.Count}):";
        }
        return Link(title + (rows.Count > 0 ? "\n• " + string.Join("\n• ", rows.Take(12).Select(Line)) : ""), "rezervace", "Rezervace zařízení");
    }

    private async Task<DianaReply> VisitorsAsync(DateOnly today)
    {
        var all = (await AllAsync<VisitorEntry>()).OrderByDescending(v => v.Date).ToList();
        if (all.Count == 0) return Link("V knize návštěv zatím nejsou žádné zápisy.", "kniha-navstev", "Kniha návštěv");

        var todayRows = all.Where(v => v.Date == today).ToList();
        var sb = new StringBuilder(todayRows.Count == 0 ? "Dnes nikdo zapsaný není." : $"Dnes zapsáno návštěv: {todayRows.Count}.");
        sb.Append("\nPoslední zápisy:");
        foreach (var v in all.Take(5))
            sb.Append($"\n• {Date(v.Date)}: {v.VisitorName}" + (string.IsNullOrWhiteSpace(v.Purpose) ? "" : $", {v.Purpose}") + (string.IsNullOrWhiteSpace(v.Place) ? "" : $" ({v.Place})"));
        return Link(sb.ToString(), "kniha-navstev", "Kniha návštěv");
    }

    private async Task<DianaReply> BoardAsync(DateOnly today)
    {
        var rows = (await AllAsync<Announcement>()).Where(a => a.ExpiresOn is null || a.ExpiresOn >= today)
            .OrderByDescending(a => a.Pinned).ThenByDescending(a => a.PublishedOn).ToList();
        if (rows.Count == 0) return Link("Na nástěnce teď nic není.", "nastenka", "Nástěnka");
        var text = $"Na nástěnce ({rows.Count}):\n• " + string.Join("\n• ", rows.Take(6).Select(a => (a.Pinned ? "📌 " : "") + $"{a.Title} ({Date(a.PublishedOn)})"));
        return Link(text, "nastenka", "Nástěnka");
    }

    // ---------------- stavy zvěře ----------------

    private static bool IsCountsQuestion(string f, List<string> species) =>
        !Any(f, "ulov", "lovit", "plan") &&
        (Has(f, "stavy zvere") || Has(f, "stav zvere") || Has(f, "jarni stav") || Has(f, "podzimni stav") || Has(f, "kmenovy stav")
         || Has(f, "stav") && species.Count > 0
         || Has(f, "kolik") && species.Count > 0 && Any(f, "mame", "zije", "je", "honitb", "jsou"));

    private async Task<DianaReply> CountsAsync(string f, int year)
    {
        var game = await _catalog.GetAsync();
        var rows = (await AllAsync<GameCount>()).Where(c => c.Year == year).ToList();
        if (rows.Count == 0) return Link($"Na rok {year} nejsou zapsané žádné stavy zvěře.", "stavy-zvere", "Stavy zvěře");

        var species = Species(game, f);
        var sb = new StringBuilder($"Stavy zvěře {year}:");
        var scoped = rows.Where(c => species.Count == 0 || species.Contains(game.Species(c.GameId), StringComparer.CurrentCultureIgnoreCase));
        foreach (var g in scoped.GroupBy(c => game.Species(c.GameId)).OrderBy(g => g.Key).Take(14))
        {
            var parts = g.GroupBy(c => c.Type).OrderBy(t => t.Key).Select(t => $"{t.Key.Cz().ToLower(Cs)} {t.Sum(c => c.Count)}");
            sb.Append($"\n• {g.Key}: {string.Join(", ", parts)}");
        }
        if (sb.ToString() == $"Stavy zvěře {year}:") sb.Append(" pro tento druh nejsou zapsané.");
        return Link(sb.ToString(), "stavy-zvere", "Stavy zvěře");
    }

    // ---------------- členové, platnost průkazů ----------------

    private static bool IsLicenseQuestion(string f) =>
        (f.Contains("zbrojn") || f.Contains("zbrojak") || f.Contains("loveck") && (f.Contains("listek") || f.Contains("listk") || f.Contains("listu")))
        && Any(f, "konci", "vyprsi", "plati", "platnost", "propad", "propadl", "kdy", "komu", "kdo", "kolik", "vyprsel");

    private async Task<DianaReply> LicensesAsync(string f, ClaimsPrincipal user, MemberRole role, DateOnly today)
    {
        var members = (await _members.GetAllAsync()).Where(m => !m.IsDeleted).ToList();

        if (Own(f) && user.GetMemberId() is { } id)
        {
            var me = members.FirstOrDefault(m => m.Id == id);
            if (me is null) return new DianaReply("Vaše údaje se mi nepodařilo najít.");
            string One(string what, DateOnly? to) => to is null ? $"{what}: platnost není zapsaná." : $"{what}: platí do {Date(to.Value)}" + (to.Value < today ? " (platnost už vypršela)." : to.Value <= today.AddDays(60) ? " (brzy končí)." : ".");
            return Link($"{One("Zbrojní průkaz", me.FirearmLicenseValidTo)}\n{One("Lovecký lístek", me.HuntingTicketValidTo)}", "clenove", "Členové");
        }

        if (!Policies.IsStaff(role)) return Denied("Platnost průkazů ostatních členů", Committee);

        var limit = today.AddDays(60);
        var soon = members
            .SelectMany(m => new[] { (m, "zbrojní průkaz", m.FirearmLicenseValidTo), (m, "lovecký lístek", m.HuntingTicketValidTo) })
            .Where(x => x.Item3 is { } d && d <= limit && x.m.Role != MemberRole.Guest)
            .OrderBy(x => x.Item3).ToList();
        if (soon.Count == 0) return Link("Nikomu nekončí zbrojní průkaz ani lovecký lístek v příštích 60 dnech a nikdo nemá propadlý.", "clenove", "Členové");
        var text = "Propadlé nebo brzy končící (do 60 dnů):\n• " + string.Join("\n• ", soon.Take(20).Select(x => $"{x.m.DisplayName}: {x.Item2} do {Date(x.Item3!.Value)}{(x.Item3 < today ? " (propadlé)" : "")}"));
        return Link(text, "clenove", "Členové");
    }

    private async Task<DianaReply> MemberCountsAsync()
    {
        var members = (await _members.GetAllAsync()).Where(m => !m.IsDeleted).ToList();
        var text = $"Spolek má {members.Count} členů a hostů: " + string.Join(", ", members.GroupBy(m => m.Role).OrderByDescending(g => g.Count()).Select(g => $"{g.Key.Cz().ToLower(Cs)} {g.Count()}")) + ".";
        return Link(text, "clenove", "Členové");
    }

    // ---------------- body zájmu, dokumenty ----------------

    private async Task<DianaReply> PointCountsAsync()
    {
        var points = await PointsAsync();
        if (points.Count == 0) return Link("V honitbě zatím nejsou zapsané žádné body zájmu.", "honitba", "Body zájmu");
        var text = $"V honitbě je {points.Count} bodů zájmu: " + string.Join(", ", points.GroupBy(p => p.Type).OrderByDescending(g => g.Count()).Select(g => $"{g.Key.Cz().ToLower(Cs)} {g.Count()}")) + ".";
        return Link(text, "honitba", "Body zájmu");
    }

    private async Task<DianaReply> DocumentsAsync(DateOnly today)
    {
        var all = await AllAsync<DocumentLink>();
        var dated = all.Where(d => d.ValidTo is not null && d.ValidTo <= today.AddDays(90)).OrderBy(d => d.ValidTo).ToList();
        if (dated.Count == 0) return Link($"Dokumentů máte {all.Count}; žádnému nekončí platnost v příštích 90 dnech.", "dokumenty", "Dokumenty");
        var text = "Dokumenty, kterým končí nebo skončila platnost (do 90 dnů):\n• " + string.Join("\n• ", dated.Take(10).Select(d => $"{d.Title}: {Date(d.ValidTo!.Value)}{(d.ValidTo < today ? " (propadlé)" : "")}"));
        return Link(text, "dokumenty", "Dokumenty");
    }
}
