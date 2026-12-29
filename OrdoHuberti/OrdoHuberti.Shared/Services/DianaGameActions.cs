using System.Globalization;
using System.Security.Claims;
using System.Text;
using System.Text.RegularExpressions;
using OrdoHuberti.Shared.Models;

namespace OrdoHuberti.Shared.Services;

/// <summary>
/// Diana vyřídí instrukce hospodáře ke zvěři: „Vlož zajíce do honitby“, „Vlož srnce do plánu lovu 12 kusů“,
/// „Nastav u srnce II. třídy cílový stav 40 a minimální stav 25“ (kterákoli hodnota plánu chovu a lovu u kterékoli zvěře).
/// Je to konverzace po krocích: z věty vezme, co v ní je, a na první chybějící údaj se zeptá (druh, Normovaná/Nenormovaná,
/// kategorie, kterou hodnotu plánu, číslo). Nic se nehádá – zejména zařazení Normovaná × Nenormovaná se vždy zjišťuje od hospodáře.
/// Služba je jen ve webu (mobilní aplikace hospodaření nemá), proto ji panel Diany získává jako volitelnou.
/// </summary>
public sealed class DianaGameActions
{
    private enum Kind { None, Include, Plan }
    private enum Ask { None, Species, List, Category, Field, Value }

    private static readonly string[] Verbs =
        ["vloz", "vlozit", "vlozte", "dej", "dat", "zarad", "zaradit", "pridej", "pridat", "zapis", "zapsat", "zadej", "zadat", "uloz",
         "nastav", "nastavit", "naplanuj", "zmen", "zmenit", "uprav", "upravit", "oprav", "aktualizuj"];

    private static readonly string[] CancelWords = ["zrusit", "zrus", "storno", "nechci", "konec", "nic"];

    private static readonly Dictionary<string, int> NumberWords = new()
    {
        ["jeden"] = 1, ["jednoho"] = 1, ["jednu"] = 1, ["dva"] = 2, ["dve"] = 2, ["dvou"] = 2, ["tri"] = 3, ["ctyri"] = 4,
        ["pet"] = 5, ["sest"] = 6, ["sedm"] = 7, ["osm"] = 8, ["devet"] = 9, ["deset"] = 10,
    };

    /// <summary>Hodnota řádku plánu (sloupce tiskopisů Mysl 1–3). Forms = tiskopisy, kde se zapisuje ručně; ostatní se dopočítají.</summary>
    private sealed record Field(string Key, string Label, string Pattern, int[] Forms);

    private static readonly Field[] Fields =
    [
        new("Kop", "A – KOP (koeficient očekávané produkce)", @"(?<![a-z])kop(?![a-z])|koeficient\w*", [1, 2]),
        new("Min", "B – Minimální stav", @"minimaln\w*", [1, 2]),
        new("Norm", "C – Normovaný stav", @"normovan\w*\s+(stav|pocet)\w*", [1, 2]),
        new("Target", "D – Cílový stav", @"cilov\w*", [1, 2]),
        new("Predicted", "E – Předpokládaný stav k 31. 3.", @"predpokladan\w*", [1, 2]),
        new("Counted", "F – Sčítaný stav k 31. 3.", @"scitan\w*(?!\s+letni)|zjisten\w*|vykazan\w*\s+stav\w*\s+v\s+bezn\w*", [1, 2, 3]),
        new("Adjusted", "G – Upravený stav", @"upraven\w*", [1, 2]),
        new("Increase", "Odchovaná a vypuštěná (jen Mysl 2)", @"odchovan\w*|prirustek|prirustk\w*", [2]),
        new("Summer", "Sčítaný letní stav (jen Mysl 2)", @"scitan\w*\s+letni\w*|letni\w*(\s+stav\w*)?", [2]),
        new("Proposed", "Návrh plánu lovu (jen Mysl 3, jinak se dopočítává)", @"navrh\w*(\s+(plan\w*\s+)?(lov|odlov)\w*)?", [3]),
        new("Approved", "Odsouhlasený plán lovu", @"odsouhlasen\w*|schvalen\w*|odlov\w*|plan\w*\s+(lov|odlov)\w*", [1, 2, 3]),
        new("Catch", "Plán odchytu", @"odchyt\w*", [1, 2]),
        new("Release", "Plán vypouštění", @"vypoust\w*|vysaz\w*|vypusten\w*", [1, 2]),
        new("LastHunt", "Lov v minulém roce (Mysl 3)", @"lov\w*\s+v\s+minulem|minul\w*\s+lov\w*", [3]),
        new("ReportedLast", "Vykázaný stav v minulém roce (Mysl 3)", @"vykazan\w*\s+stav\w*\s+v\s+minulem|stav\w*\s+v\s+minulem|minul\w*\s+stav\w*", [3]),
        new("NextPredicted", "Předpokládaný stav k 31. 3. příštího roku", @"pristi\w*", []),
    ];

    private static bool IsDecimal(string key) => key == "Kop";

    private static decimal? GetVal(HuntPlanLine l, string key) => key switch
    {
        "Kop" => l.Kop, "Min" => l.Min, "Norm" => l.Norm, "Target" => l.Target, "Predicted" => l.Predicted, "Counted" => l.Counted,
        "Adjusted" => l.Adjusted, "Increase" => l.Increase, "Summer" => l.SummerBefore, "Proposed" => l.Proposed,
        "Approved" => l.Approved, "Catch" => l.Catch, "Release" => l.Release, "LastHunt" => l.LastYearHunt,
        "ReportedLast" => l.ReportedLast, _ => null,
    };

    private static void SetVal(HuntPlanLine l, string key, decimal v)
    {
        var i = (int)v;
        switch (key)
        {
            case "Kop": l.Kop = v; break;
            case "Min": l.Min = i; break;
            case "Norm": l.Norm = i; break;
            case "Target": l.Target = i; break;
            case "Predicted": l.Predicted = i; break;
            case "Counted": l.Counted = i; break;
            case "Adjusted": l.Adjusted = i; break;
            case "Increase": l.Increase = i; break;
            case "Summer": l.SummerBefore = i; break;
            case "Proposed": l.Proposed = i; break;
            case "Approved": l.Approved = i; break;
            case "Catch": l.Catch = i; break;
            case "Release": l.Release = i; break;
            case "LastHunt": l.LastYearHunt = i; break;
            case "ReportedLast": l.ReportedLast = i; break;
        }
    }

    private static Field FieldOf(string key) => Fields.First(f => f.Key == key);

    private readonly IGameCatalogService _catalog;
    private readonly ICrudService<GameSeason> _seasons;
    private readonly ICrudService<HuntPlan> _plans;
    private readonly ICrudService<HuntPlanLine> _lines;
    private readonly ICrudService<GameCount> _counts;
    private readonly ICrudService<PlanParameter> _parameters;
    private readonly ListTransferNotifier _notifier;

    public DianaGameActions(IGameCatalogService catalog, ICrudService<GameSeason> seasons, ICrudService<HuntPlan> plans,
        ICrudService<HuntPlanLine> lines, ICrudService<GameCount> counts, ICrudService<PlanParameter> parameters,
        ListTransferNotifier notifier)
    {
        _catalog = catalog;
        _seasons = seasons;
        _plans = plans;
        _lines = lines;
        _counts = counts;
        _parameters = parameters;
        _notifier = notifier;
    }

    // Rozpracovaná konverzace (služba je scoped, tedy jedna na uživatele a spojení).
    private Kind kind;
    private Ask ask;
    private string? species;
    private List<string> speciesOptions = [];
    // Více různých druhů v jedné větě při zařazení do honitby („prase, srnec“); perList = rozdělení „srnec normovaná, prase nenormovaná“.
    private List<string> speciesList = [];
    private Dictionary<string, bool> perList = new();
    private bool? normovana;
    private int? year;
    private (Guid GameId, int AgeClass)? line;
    private List<(Guid GameId, int AgeClass)> lineOptions = [];
    private List<string> fieldOptions = [];
    private List<string> wanted = [];
    private Dictionary<string, decimal> values = new();
    private bool defaultApproved;
    private string initialFolded = "";

    private void Reset()
    {
        kind = Kind.None;
        ask = Ask.None;
        species = null;
        speciesOptions = [];
        speciesList = [];
        perList = new();
        normovana = null;
        year = null;
        line = null;
        lineOptions = [];
        fieldOptions = [];
        wanted = [];
        values = new();
        defaultApproved = false;
        initialFolded = "";
    }

    /// <summary>Vrací null, když věta není instrukce ke zvěři ani odpověď na Dianinu otázku; pak rozhodují ostatní části Diany.</summary>
    public async Task<DianaReply?> TryHandleAsync(string? text, ClaimsPrincipal user, DateTime now)
    {
        var folded = DianaAssistant.Fold((text ?? "").Trim());
        if (folded.Length == 0) return null;
        var active = kind != Kind.None;

        try
        {
            if (active && CancelWords.Any(w => Has(folded, w)))
            {
                Reset();
                return new DianaReply("Dobře, zrušila jsem to. Nic jsem neuložila.");
            }

            var game = await _catalog.GetAsync();
            var started = DetectKind(folded, game);
            if (started is null && !active) return null;

            if (!user.IsHospodar())
            {
                Reset();
                return started is null ? null : new DianaReply("Zvěř do honitby a do plánu zapisuje jen myslivecký hospodář. Obraťte se na něj, nebo se mu přihlaste jako hospodář.");
            }

            if (started is { } k)
            {
                Reset();
                kind = k;
                initialFolded = folded;
                defaultApproved = Regex.IsMatch(folded, @"planu\s+(lovu|odlovu)(?![a-z])");
                Parse(folded, game);
            }
            else if (!Parse(folded, game))
            {
                // Dotaz nebo věta, která se k otázce nevztahuje: nechme ji ostatním částem Diany.
                if (folded.Contains('?') || folded.Contains("kolik") || folded.Contains("kdy ")) { Reset(); return null; }
                return Reprompt(await AdvanceAsync(game, now), "Tomu jsem nerozuměla. ");
            }

            return await AdvanceAsync(game, now);
        }
        catch (Exception)
        {
            Reset();
            return new DianaReply("Akci se mi nepodařilo dokončit. Zkontrolujte prosím, co je uložené v Hospodaření → Zvěř v honitbě a Plány, a zkuste to znovu.");
        }
    }

    private static DianaReply Reprompt(DianaReply reply, string prefix) => reply with { Message = prefix + reply.Message };

    private static bool Has(string folded, string word) => DianaAssistant.ContainsWord(folded, word);

    // ---------------- rozpoznání záměru a údajů ----------------

    private static Kind? DetectKind(string folded, GameLookup game)
    {
        if (!Verbs.Any(v => Has(folded, v))) return null;
        var hasSpecies = Species(game, folded).Count > 0;

        var includeTarget = Regex.IsMatch(folded, @"(do|k)\s+(honitby|honitbe|evidence|seznamu)|(do|mezi|k)\s+(nenormovan|normovan)(?!\w*\s+(stav|pocet))");
        var planTarget = Regex.IsMatch(folded, @"(?<![a-z0-9])(do|v|ve|na)\s+planu|(?<![a-z0-9])plan\w*\s+(lovu|chovu|odlovu|odchytu|vypousteni)");
        if (planTarget || (!includeTarget && hasSpecies && FieldMatches(folded).Count > 0))
        {
            if (!hasSpecies && FieldMatches(folded).Count == 0 && !Regex.IsMatch(folded, @"lov|chov")) return null;
            return Kind.Plan;
        }

        return includeTarget && (hasSpecies || folded.Contains("zver")) ? Kind.Include : null;
    }

    private static List<string> Species(GameLookup game, string folded)
    {
        // „normovaná“ ani „normovaný stav“ nesmí být omylem poznáno jako druh.
        var cleaned = Regex.Replace(folded, @"(?<![a-z0-9])(nenormovan|normovan)\w*", " ");
        return DianaDataAnswers.Species(game, cleaned);
    }

    private static List<(Field F, int Start, int End)> FieldMatches(string folded)
    {
        var all = new List<(Field F, int Start, int End)>();
        foreach (var f in Fields)
            foreach (Match m in Regex.Matches(folded, @"(?<![a-z0-9])(?:" + f.Pattern + ")"))
                all.Add((f, m.Index, m.Index + m.Length));
        // Při překryvu vyhrává delší shoda („sčítaný letní stav“ před „sčítaný“).
        var kept = new List<(Field F, int Start, int End)>();
        foreach (var c in all.OrderByDescending(c => c.End - c.Start).ThenBy(c => c.Start))
            if (!kept.Any(k => c.Start < k.End && k.Start < c.End)) kept.Add(c);
        return kept.OrderBy(c => c.Start).ToList();
    }

    /// <summary>Vezme z věty všechny údaje, které zatím chybí. Vrací, zda se něco nového zjistilo.</summary>
    private bool Parse(string folded, GameLookup game)
    {
        var before = (species, speciesOptions.Count, speciesList.Count, perList.Count, normovana, year, line, wanted.Count, values.Count);
        var bare = Regex.IsMatch(folded, @"^\s*\d{1,3}\s*\.?\s*\)?\s*$");

        if (species is null)
        {
            var picked = ask == Ask.Species && speciesOptions.Count > 1 ? PickIndex(speciesOptions, folded, bareNumberIsIndex: true) : null;
            if (picked is { } i) { species = speciesOptions[i]; speciesOptions = []; }
            else
            {
                var found = Species(game, folded);
                if (found.Count == 1) { species = found[0]; speciesOptions = []; speciesList = []; }
                else if (found.Count > 1)
                {
                    // Různá slova ve větě (srnec, prase) při zařazení znamenají „všechny“; jedno slovo shodné s více druhy (jelena → jelen, jelenec) je nejednoznačné.
                    if (kind == Kind.Include && found.Select(n => SpeciesToken(n, folded)).Distinct().Count() == found.Count) { speciesList = found; speciesOptions = []; }
                    else speciesOptions = found;
                }
            }
        }

        if (kind == Kind.Include && speciesList.Count > 1 && perList.Count == 0) AssignPerSpecies(folded);

        if (normovana is null && perList.Count == 0)
        {
            var forList = Regex.Replace(folded, @"normovan\w*\s+(stav|pocet)\w*", " ");
            if (Regex.IsMatch(forList, @"(?<![a-z0-9])nenormovan")) normovana = false;
            else if (Regex.IsMatch(forList, @"(?<![a-z0-9])normovan")) normovana = true;
        }

        year ??= ParseYear(folded);

        if (ask == Ask.Category && lineOptions.Count > 1 && line is null)
        {
            var labels = lineOptions.Select(o => Tail(game, o)).ToList();
            var i = bare ? BareIndex(folded, lineOptions.Count) : PickIndex(labels, folded, bareNumberIsIndex: false);
            if (i is { } idx) line = lineOptions[idx];
        }

        if (kind == Kind.Plan)
        {
            var matches = FieldMatches(folded);
            foreach (var m in matches) if (!wanted.Contains(m.F.Key)) wanted.Add(m.F.Key);

            if (ask == Ask.Field && bare && fieldOptions.Count > 0)
            {
                if (BareIndex(folded, fieldOptions.Count) is { } fi && !wanted.Contains(fieldOptions[fi])) wanted.Add(fieldOptions[fi]);
            }
            else if (!(bare && ask is Ask.Species or Ask.Category))
            {
                if (matches.Count == 0 && wanted.Count == 0 && defaultApproved) wanted.Add("Approved");
                AssignValues(folded, matches);
            }
        }

        return before != (species, speciesOptions.Count, speciesList.Count, perList.Count, normovana, year, line, wanted.Count, values.Count);
    }

    private static string FirstWord(string name) =>
        DianaAssistant.Fold(name).Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";

    private static int SpeciesPos(string name, string folded)
    {
        var word = FirstWord(name);
        var stem = word.Length <= 4 ? word : word[..Math.Max(3, word.Length - 2)];
        var m = Regex.Match(folded, @"(?<![a-z0-9])" + Regex.Escape(stem));
        return m.Success ? m.Index : -1;
    }

    private static string SpeciesToken(string name, string folded)
    {
        var pos = SpeciesPos(name, folded);
        return pos < 0 ? name : Regex.Match(folded[pos..], @"^[a-z0-9]+").Value;
    }

    // Věta zmiňuje oba seznamy („srnec normovaná, prase nenormovaná“): každý druh dostane nejbližší následující slovo, jinak nejbližší předchozí.
    private void AssignPerSpecies(string folded)
    {
        var cleaned = Regex.Replace(folded, @"normovan\w*\s+(stav|pocet)\w*", m => new string(' ', m.Length));
        var words = Regex.Matches(cleaned, @"(?<![a-z0-9])(nenormovan|normovan)\w*").Select(m => (m.Index, Not: m.Value.StartsWith("nenormovan", StringComparison.Ordinal))).ToList();
        if (words.Select(w => w.Not).Distinct().Count() < 2) return;

        var pos = speciesList.Select(s => (Name: s, Pos: SpeciesPos(s, cleaned))).Where(p => p.Pos >= 0).OrderBy(p => p.Pos).ToList();
        var result = new Dictionary<string, bool>();
        for (var i = 0; i < pos.Count; i++)
        {
            var prevPos = i > 0 ? pos[i - 1].Pos : -1;
            var nextPos = i + 1 < pos.Count ? pos[i + 1].Pos : int.MaxValue;
            var after = words.Where(w => w.Index > pos[i].Pos && w.Index < nextPos).OrderBy(w => w.Index).ToList();
            var preceding = words.Where(w => w.Index < pos[i].Pos && w.Index > prevPos).OrderByDescending(w => w.Index).ToList();
            var pick = after.Count > 0 ? after[0] : preceding.Count > 0 ? preceding[0] : ((int Index, bool Not)?)null;
            if (pick is { } p) result[pos[i].Name] = !p.Not;
        }
        if (result.Count == speciesList.Count) perList = result;
    }

    private static int? BareIndex(string folded, int max)
    {
        var n = int.Parse(Regex.Match(folded, @"\d+").Value, CultureInfo.InvariantCulture);
        return n >= 1 && n <= max ? n - 1 : null;
    }

    private static int? ParseYear(string folded)
    {
        var m = Regex.Match(folded, @"(?<!\d)(20\d\d)\s*/\s*20\d\d(?!\d)");
        if (m.Success) return int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        m = Regex.Match(folded, @"(?<!\d)(20\d\d)(?!\d)");
        return m.Success ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : null;
    }

    // Čísla ve větě bez roků, dat a údajů typu „do 2 let“, které patří k názvu kategorie, ne k hodnotě.
    private static List<(int Pos, decimal Val)> Numbers(string folded)
    {
        static string Blank(Match m) => new(' ', m.Length);
        var s = Regex.Replace(folded, @"(?<!\d)20\d\d\s*/\s*20\d\d(?!\d)|(?<!\d)20\d\d(?!\d)|\d{1,2}\s*\.\s*\d{1,2}\s*\.|\d+\s*(let|leta|roku|mesic\w*)(?![a-z])", Blank);
        s = Regex.Replace(s, @"(?<![a-z0-9])(" + string.Join("|", NumberWords.Keys) + @")(?![a-z0-9])",
            m => NumberWords[m.Value].ToString(CultureInfo.InvariantCulture).PadRight(m.Length));
        var list = new List<(int, decimal)>();
        foreach (Match m in Regex.Matches(s, @"(?<![\d.,])\d+(?:[.,]\d+)?"))
            if (decimal.TryParse(m.Value.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var v)) list.Add((m.Index, v));
        return list;
    }

    private void AssignValues(string folded, List<(Field F, int Start, int End)> matches)
    {
        var nums = Numbers(folded);
        if (nums.Count == 0) return;

        if (matches.Count == 0)
        {
            var queue = new Queue<decimal>(nums.Select(n => n.Val));
            foreach (var key in wanted.Where(k => !values.ContainsKey(k)).ToList())
            {
                if (queue.Count == 0) break;
                values[key] = queue.Dequeue();
            }
            return;
        }

        var used = new HashSet<int>();
        for (var i = 0; i < matches.Count; i++)
        {
            var (f, start, end) = matches[i];
            var nextStart = i + 1 < matches.Count ? matches[i + 1].Start : int.MaxValue;
            var prevEnd = i > 0 ? matches[i - 1].End : 0;
            var idx = nums.FindIndex(n => !used.Contains(n.Pos) && n.Pos >= end && n.Pos < nextStart);
            if (idx < 0) idx = nums.FindLastIndex(n => !used.Contains(n.Pos) && n.Pos < start && n.Pos >= prevEnd);
            if (idx < 0) continue;
            used.Add(nums[idx].Pos);
            values[f.Key] = nums[idx].Val;
        }
    }

    private static readonly string[] StopTokens = ["vek", "trida"];

    private static bool IsRoman(string t) => t.Length > 0 && t.All(c => c == 'i');

    private static IEnumerable<string> Tokens(string label) =>
        Regex.Split(DianaAssistant.Fold(label), "[^a-z0-9]+").Where(t => (t.Length >= 3 && !StopTokens.Contains(t)) || IsRoman(t));

    private static bool TokenMatches(string folded, string token)
    {
        if (IsRoman(token)) return Regex.IsMatch(folded, @"(?<![a-z0-9])" + token + @"(?![a-z0-9])");
        var t = Stem(token);
        var need = Math.Min(t.Length, 4);
        return Regex.Split(folded, "[^a-z0-9]+").Select(Stem).Any(w => w.Length >= need && w.StartsWith(t[..need], StringComparison.Ordinal));
    }

    // Hrubý kmen kvůli skloňování: srna/srny/srnou, srnec/srnce/srncem, danek/danka.
    private static string Stem(string w)
    {
        w = Regex.Replace(w, "(ec|ek)$", m => m.Value[1].ToString());
        return Regex.Replace(w, "(em|ou|[aeiuy])+$", "");
    }

    /// <summary>Vybere položku podle slov ve větě; jen když je nejlepší shoda jednoznačná.</summary>
    private static int? PickIndex(IReadOnlyList<string> labels, string folded, bool bareNumberIsIndex)
    {
        if (bareNumberIsIndex && Regex.IsMatch(folded, @"^\s*\d{1,2}\s*\.?\s*\)?\s*$")) return BareIndex(folded, labels.Count);
        var scores = labels.Select(l => Tokens(l).Count(t => TokenMatches(folded, t))).ToList();
        var max = scores.Max();
        return max > 0 && scores.Count(s => s == max) == 1 ? scores.IndexOf(max) : null;
    }

    // ---------------- vedení rozhovoru ----------------

    private async Task<DianaReply> AdvanceAsync(GameLookup game, DateTime now)
    {
        if (kind == Kind.Include && species is null && speciesList.Count > 1) return await IncludeManyAsync(game);

        if (species is null)
        {
            ask = Ask.Species;
            if (speciesOptions.Count > 1)
                return new DianaReply("Kterou zvěř myslíte?\n" + Numbered(speciesOptions) + "\nNapište číslo nebo název (nebo „zrušit“).");
            return new DianaReply($"Kterou zvěř mám {(kind == Kind.Include ? "zařadit do honitby" : "zapsat do plánu")}? Napište třeba „zajíc“, „srnec“ nebo „bažant obecný“." +
                (kind == Kind.Include ? " Můžete jich uvést víc najednou: „prase, srnec“." : ""));
        }

        var rows = game.AllRows.Where(g => g.SpeciesName.Equals(species, StringComparison.CurrentCultureIgnoreCase)).ToList();
        if (rows.Count == 0)
        {
            Reset();
            return new DianaReply("Tuto zvěř jsem v seznamu zvěře nenašla.");
        }
        rows = rows.Where(r => r.Category == rows[0].Category).ToList();
        var name = rows[0].SpeciesName;
        var listed = rows.Any(r => r.IsNormovana || r.IsNenormovana);
        var prefix = "";

        if (kind == Kind.Include)
        {
            if (normovana is null)
            {
                ask = Ask.List;
                return new DianaReply(ListQuestion(name, listed ? "Zvěř už v honitbě zařazená je; změním její zařazení. " : ""));
            }
            var (_, message, url) = await IncludeAsync(rows, normovana.Value);
            Reset();
            return new DianaReply(message, url, true);
        }

        // Do plánu jde jen zvěř zařazená v Normovaná nebo Nenormovaná; vypouštěná zvěř je výjimka (řádek se přidá jen kvůli vypouštění).
        var releaseOnly = wanted.Count > 0 && wanted.All(k => k == "Release");
        if (!listed && !releaseOnly)
        {
            if (PlanForms.FormForRelease(rows[0]) is null)
            {
                Reset();
                return new DianaReply($"Zvěř {name} nemá v plánech chovu a lovu vlastní tiskopis (plán je jen pro spárkatou a drobnou zvěř), takže ji do plánu zapsat neumím.");
            }
            if (normovana is null)
            {
                ask = Ask.List;
                return new DianaReply(ListQuestion(name, $"Zvěř {name} ještě není v honitbě zařazená a do plánu lze zapsat jen zařazenou zvěř. Nejdřív ji zařadím. "));
            }
            var (_, includeMessage, _) = await IncludeAsync(rows, normovana.Value);
            prefix = includeMessage + "\n";
            game = await _catalog.GetAsync();
            rows = game.AllRows.Where(g => g.SpeciesName.Equals(name, StringComparison.CurrentCultureIgnoreCase) && g.Category == rows[0].Category).ToList();
        }

        var form = releaseOnly ? PlanForms.FormForRelease(rows[0]) : PlanForms.FormFor(rows[0]);
        if (form is null)
        {
            Reset();
            return new DianaReply(prefix + $"Zvěř {name} nemá v plánech chovu a lovu tiskopis, takže ji do plánu zapsat neumím.");
        }

        var options = LineOptions(rows);
        if (line is null)
        {
            if (options.Count == 1) line = options[0];
            // Kategorie mohla být ve větě rovnou („srnec II. třída“, „srna“).
            else if (PickIndex(options.Select(o => Tail(game, o)).ToList(), initialFolded, bareNumberIsIndex: false) is { } picked) line = options[picked];
            else
            {
                ask = Ask.Category;
                lineOptions = options;
                return new DianaReply(prefix + $"Zvěř {name} má víc kategorií. Kterou myslíte?\n" + Numbered(options.Select(o => Label(game, o)).ToList()) + "\nNapište číslo nebo název kategorie (nebo „zrušit“).");
            }
        }

        var lineLabel = Label(game, line.Value);
        var avail = Fields.Where(f => f.Forms.Contains(form.Value)).ToList();

        var rejected = wanted.Where(k => avail.All(a => a.Key != k)).ToList();
        if (rejected.Count > 0)
        {
            foreach (var k in rejected) { wanted.Remove(k); values.Remove(k); }
            prefix += "Do plánu zvěře " + name + " nezapisuji: " + string.Join(", ", rejected.Select(k => $"„{FieldOf(k).Label}“")) +
                " (je dopočítávaná tlačítkem Dopočítat, nebo ji tiskopis této zvěře nemá).\n";
            if (wanted.Count == 0)
            {
                Reset();
                return new DianaReply(prefix.TrimEnd());
            }
        }

        if (wanted.Count == 0)
        {
            ask = Ask.Field;
            fieldOptions = avail.Select(f => f.Key).ToList();
            return new DianaReply(prefix + $"Kterou hodnotu plánu u „{lineLabel}“ mám zapsat?\n" + Numbered(avail.Select(f => f.Label).ToList()) +
                "\nNapište číslo nebo název s hodnotou, třeba „cílový stav 40“ (nebo „zrušit“).");
        }

        // Počet kusů musí být celé nezáporné číslo, KOP nezáporné číslo.
        var invalid = values.Where(v => v.Value < 0 || (!IsDecimal(v.Key) && v.Value != decimal.Truncate(v.Value))).Select(v => v.Key).ToList();
        if (invalid.Count > 0)
        {
            foreach (var k in invalid) values.Remove(k);
            prefix += "Hodnota " + string.Join(", ", invalid.Select(k => $"„{FieldOf(k).Label}“")) + " musí být celé nezáporné číslo.\n";
        }

        var missing = wanted.FirstOrDefault(k => !values.ContainsKey(k));
        if (missing is not null)
        {
            ask = Ask.Value;
            var more = wanted.Count(k => !values.ContainsKey(k)) > 1 ? " (potom se zeptám na další)" : "";
            return new DianaReply(prefix + $"Jakou hodnotu zapsat do „{FieldOf(missing).Label}“ u „{lineLabel}“?{more}");
        }

        return await SavePlanAsync(game, now, prefix, line.Value);
    }

    private async Task<DianaReply> IncludeManyAsync(GameLookup game)
    {
        if (normovana is null && perList.Count == 0)
        {
            ask = Ask.List;
            return new DianaReply($"Zařadím do honitby: {string.Join(", ", speciesList)}. Do kterého seznamu?\n" +
                "• Normovaná – pro druh jsou v honitbě stanoveny stavy (musí mít zákonem danou dobu lovu).\n" +
                "• Nenormovaná – stavy pro druh stanoveny nejsou.\n" +
                $"Napište „normovaná“ nebo „nenormovaná“ pro všechny, nebo každý zvlášť: „{FirstWord(speciesList[0])} normovaná, {FirstWord(speciesList[1])} nenormovaná“ (nebo „zrušit“). Sama to nerozhoduji.");
        }

        var messages = new List<string>();
        var added = new List<(int N, int NN)>();
        string? url = null;
        foreach (var name in speciesList)
        {
            var rows = game.AllRows.Where(g => g.SpeciesName.Equals(name, StringComparison.CurrentCultureIgnoreCase)).ToList();
            if (rows.Count == 0) continue;
            rows = rows.Where(r => r.Category == rows[0].Category).ToList();
            var wantNormovana = perList.TryGetValue(name, out var v) ? v : normovana!.Value;
            var (_, message, listUrl) = await IncludeAsync(rows, wantNormovana, added);
            messages.Add("• " + message);
            url ??= listUrl;
        }

        _notifier.Notify(added.Sum(a => a.N), added.Sum(a => a.NN));
        Reset();
        if (messages.Count == 0) return new DianaReply("Tuto zvěř jsem v seznamu zvěře nenašla.");
        return new DianaReply("Hotovo:\n" + string.Join("\n", messages), url, true);
    }

    private static string Numbered(IReadOnlyList<string> items) =>
        string.Join("\n", items.Select((s, i) => $"{i + 1}) {s}"));

    private static string ListQuestion(string name, string intro) =>
        $"{intro}Do kterého seznamu {name} zařadit?\n" +
        "• Normovaná – pro druh jsou v honitbě stanoveny stavy (musí mít zákonem danou dobu lovu).\n" +
        "• Nenormovaná – stavy pro druh stanoveny nejsou.\n" +
        "Napište „normovaná“ nebo „nenormovaná“ (nebo „zrušit“). Sama to nerozhoduji.";

    private static bool HasSeason(GameSeason s) => s.FromDay is not null && s.FromMonth is not null && s.ToDay is not null && s.ToMonth is not null;

    private static List<(Guid GameId, int AgeClass)> LineOptions(List<GameSeason> rows)
    {
        static int SexOrder(GameSex s) => s switch { GameSex.Male => 0, GameSex.Female => 1, GameSex.Young => 2, _ => 3 };
        return rows
            .OrderBy(g => SexOrder(PlanForms.SexOf(g))).ThenBy(g => g.AgeSexCategory)
            .SelectMany(g => (PlanForms.HasAgeClasses(g) ? new[] { 1, 2, 3 } : new[] { 0 }).Select(c => (g.Id, c)))
            .ToList();
    }

    private static string Label(GameLookup game, (Guid GameId, int AgeClass) o) =>
        game.Find(o.GameId) is { } g ? PlanForms.LineName(g, o.AgeClass) : "—";

    // Text bez názvu druhu, aby se podle něj dala rozlišit kategorie (všechny mají stejný druh).
    private static string Tail(GameLookup game, (Guid GameId, int AgeClass) o)
    {
        var label = Label(game, o);
        var name = game.Species(o.GameId);
        return label.StartsWith(name, StringComparison.CurrentCultureIgnoreCase) ? label[name.Length..].Trim(' ', '–', '-') : label;
    }

    // ---------------- zařazení do honitby ----------------

    // Se `added` se odznaky na záložkách neoznamují hned, ale volání je shrne (notifier ukazuje jen poslední oznámení).
    private async Task<(bool Normovana, string Message, string Url)> IncludeAsync(List<GameSeason> rows, bool wantNormovana, List<(int N, int NN)>? added = null)
    {
        var name = rows[0].SpeciesName;
        var noSeason = false;
        if (wantNormovana && !rows.All(HasSeason))
        {
            wantNormovana = false;
            noSeason = true;
        }

        var ids = rows.Select(r => r.Id).ToHashSet();
        var all = (await _seasons.GetAllAsync()).Where(r => ids.Contains(r.Id)).ToList();
        var alreadyThere = all.All(r => r.IsNormovana == wantNormovana && r.IsNenormovana == !wantNormovana);
        int addedN = 0, addedNN = 0;

        if (!alreadyThere)
        {
            foreach (var r in all)
            {
                var wasListed = r.IsNormovana || r.IsNenormovana;
                var wasN = r.IsNormovana;
                var wasNN = r.IsNenormovana;
                r.IsNormovana = wantNormovana;
                r.IsNenormovana = !wantNormovana;
                if (r.IsNormovana && !wasN) addedN++;
                if (r.IsNenormovana && !wasNN) addedNN++;
                if (!wasListed) r.CopySeasonToHunt();
                await _seasons.UpdateAsync(r);
            }
            if (added is null) _notifier.Notify(addedN, addedNN);
            else added.Add((addedN, addedNN));
        }

        var list = wantNormovana ? "Normovaná" : "Nenormovaná";
        var sb = new StringBuilder();
        sb.Append(alreadyThere ? $"{name} už v seznamu {list} je." : $"{name} jsem zařadila do seznamu {list} (přeneseno kategorií: {all.Count}).");
        if (noSeason) sb.Append(" Normovaná být nemůže, protože pro ni nemám zákonem danou dobu lovu, proto je mezi nenormovanou.");
        return (wantNormovana, sb.ToString(), $"hospodareni/zver?tab={(wantNormovana ? "normovana" : "nenormovana")}");
    }

    // ---------------- zápis do plánu chovu a lovu ----------------

    private async Task<DianaReply> SavePlanAsync(GameLookup game, DateTime now, string prefix, (Guid GameId, int AgeClass) target)
    {
        var g = game.Find(target.GameId)!;
        var cs = CultureInfo.GetCultureInfo("cs-CZ");
        var calendar = new PlanCalendar(await _parameters.GetAllAsync());
        var planYear = year ?? calendar.SuggestedPlanYear(DateOnly.FromDateTime(now));

        var plans = (await _plans.GetAllAsync()).ToList();
        var plan = plans.FirstOrDefault(p => p.YearFrom == planYear);
        var created = plan is null;
        var all = (await _lines.GetAllAsync()).ToList();
        var counts = (await _counts.GetAllAsync()).Where(c => c.Type == CountType.Spring && c.Year == planYear).ToList();
        var prevPlan = plans.FirstOrDefault(p => p.YearFrom == planYear - 1);
        var prev = prevPlan is null ? [] : all.Where(l => l.PlanId == prevPlan.Id).ToList();

        if (plan is null)
        {
            plan = new HuntPlan { YearFrom = planYear };
            await _plans.AddAsync(plan);
            // Nový plán se zakládá stejně jako na stránce Plány: s řádky veškeré zařazené zvěře.
            foreach (var row in game.AllRows.Where(r => PlanForms.FormFor(r) is not null))
                foreach (var cls in PlanForms.HasAgeClasses(row) ? new[] { 1, 2, 3 } : new[] { 0 })
                    await _lines.AddAsync(NewLine(plan, row, cls, false, prev, counts));
            all = (await _lines.GetAllAsync()).ToList();
        }

        var planLine = all.FirstOrDefault(l => l.PlanId == plan.Id && l.GameId == target.GameId && l.AgeClass == target.AgeClass);
        var isNew = planLine is null;
        planLine ??= NewLine(plan, g, target.AgeClass, PlanForms.FormFor(g) is null, prev, counts);

        var changes = new List<string>();
        foreach (var key in wanted)
        {
            var old = GetVal(planLine, key);
            SetVal(planLine, key, values[key]);
            var text = values[key].ToString(IsDecimal(key) ? "0.##" : "0", cs);
            changes.Add($"• {FieldOf(key).Label}: {text}" + (old is { } o && o != values[key] ? $" (dříve {o.ToString("0.##", cs)})" : ""));
        }
        if (isNew) await _lines.AddAsync(planLine); else await _lines.UpdateAsync(planLine);

        _notifier.NotifyPlanChanged(planYear);

        var sb = new StringBuilder(prefix);
        sb.Append($"Hotovo: do plánu {plan.YearText} jsem u „{PlanForms.LineName(g, target.AgeClass)}“ zapsala:\n").Append(string.Join("\n", changes));
        if (created) sb.Append($"\nPlán {plan.YearText} jsem nově založila a doplnila řádky zařazené zvěře.");
        else if (year is null) sb.Append("\nPoužila jsem rok, na který se plán právě zpracovává; jiný rok napište do věty (např. „2027/2028“).");
        sb.Append("\nOdvozené hodnoty dopočítáte na stránce Plány tlačítkem Dopočítat; do plnění plánu v Úlovcích se plán přenáší tlačítkem „Přenést odsouhlasený plán do plnění plánu“.");

        Reset();
        return new DianaReply(sb.ToString(), "hospodareni/plany", true);
    }

    // Nový řádek přebírá z loňského plánu stavy a normované hodnoty a ze sčítání letošní sčítaný stav (jako „Doplnit zvěř ze seznamu“).
    private static HuntPlanLine NewLine(HuntPlan plan, GameSeason g, int cls, bool isRelease, List<HuntPlanLine> prev, List<GameCount> counts)
    {
        var p = prev.FirstOrDefault(x => x.GameId == g.Id && x.AgeClass == cls);
        var l = new HuntPlanLine
        {
            PlanId = plan.Id, GameId = g.Id, AgeClass = cls, IsRelease = isRelease,
            Kop = p?.Kop, Min = p?.Min, Norm = p?.Norm, Target = p?.Target, Predicted = p?.NextPredicted,
        };
        if (cls == 0 && counts.Any(c => c.GameId == g.Id)) l.Counted = counts.Where(c => c.GameId == g.Id).Sum(c => c.Count);
        return l;
    }
}
