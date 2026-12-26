using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using OrdoHuberti.Shared.Models;

namespace OrdoHuberti.Shared.Services;

/// <summary>Odpověď Diany: text, případně adresa stránky a příznak, zda se má uživatel hned přesměrovat.</summary>
public sealed record DianaReply(string Message, string? Url = null, bool Go = false, string? LinkText = null);

/// <summary>
/// Pravidlový asistent bez externí AI: z textu přání pozná záměr a podle role uživatele ho buď přesměruje
/// na stránku, předvyplní formulář (přes parametry adresy), nebo vysvětlí, jak to udělat a kdo to smí.
/// </summary>
public static class DianaAssistant
{
    private enum Access { Any, FullMember, MapView, Staff, Manage }

    private sealed record Target(
        string Key, string Title, string Path, Access View, string[] Keywords, string Explain,
        Access? Add = null, string? AddPath = null, string[]? AddKeywords = null, bool GoOnQuestion = false);

    private static readonly Target[] Targets =
    {
        new("home", "Přehled", "", Access.Any,
            new[] { "prehled", "dashboard", "uvodni", "domu", "pocasi", "smim lovit", "co dnes", "doba lovu dnes", "dnes lovit", "startpage" },
            "Na Přehledu je počasí, nejbližší akce a karta „Co smíš dnes lovit“ s druhy zvěře, které lze dnes v honitbě lovit.",
            GoOnQuestion: true),
        new("akce", "Akce a pozvánky", "akce", Access.Any,
            new[] { "akce", "akci", "pozvank", "nahank", "brigad", "schuz", "zkousk", "scitani", "spolecny lov", "ples" },
            "Akce (naháňky, společné lovy, brigády, schůze…) vidí všichni přihlášení a u každé potvrzují účast. Zakládat a rušit je smí jen hospodář, předseda nebo administrátor.",
            Access.Manage, "akce?pridat=1", new[] { "akci", "akce", "nahank", "brigad", "schuz", "zkousk", "scitani", "spolecny lov", "pozvank", "ples" }),
        new("ulovky", "Lovecký deník", "ulovky", Access.FullMember,
            new[] { "ulov", "denik", "uloveno", "zapsat uloven" },
            "V loveckém deníku jsou úlovky a plnění plánu odlovu. Úlovek zapisuje každý řádný člen sám za sebe, hospodář může upravit všechny.",
            Access.FullMember, "ulovky?pridat=1", new[] { "ulov" }),
        new("mapa", "Mapa honitby", "honitba/mapa", Access.MapView,
            new[] { "mapa", "mapu", "mapy", "hranic", "gps", "kde jsem" },
            "Mapa honitby ukazuje hranice honitby a vaši polohu. Vidí ji členové, honci a adepti; mimo honitbu ukáže, jak daleko od ní jste."),
        new("honitba", "Body zájmu", "honitba", Access.FullMember,
            new[] { "bod zajmu", "body zajmu", "posed", "krmelec", "honitba" },
            "Body zájmu (posedy, krmelce, slaniska…) vidí všichni řádní členové. Přidávat je smí hospodář, předseda nebo administrátor.",
            Access.Manage, "honitba?pridat=1", new[] { "bod", "posed", "krmelec" }),
        new("clenove", "Členové", "clenove", Access.Staff,
            new[] { "clen", "clenk", "seznam clenu", "lidi", "adresar" },
            "Seznam členů a jejich osobní údaje vidí jen výbor. Přidávat členy, zakládat jim účty a měnit hesla smí hospodář, předseda nebo administrátor.",
            Access.Manage, "clenove?pridat=1", new[] { "clena", "clenku", "clen" }),
        new("krmeni", "Krmení a solení", "krmeni", Access.FullMember,
            new[] { "krmen", "solen", "slanisk" },
            "Krmení a solení zapisují a vidí řádní členové."),
        new("stavy", "Stavy zvěře", "stavy-zvere", Access.FullMember,
            new[] { "stav zvere", "stavy zvere", "sciteni zvere", "pocty zvere", "jarni stav", "stavy" },
            "Stavy zvěře (jarní a letní sčítání) vidí a zapisují řádní členové."),
        new("uhyn", "Uhynulá zvěř", "uhyn", Access.FullMember,
            new[] { "uhyn", "nalez", "padla zver", "uhynul" },
            "Uhynulou zvěř (nálezy, příčina úhynu) zapisují řádní členové."),
        new("skody", "Škody zvěří", "skody", Access.FullMember,
            new[] { "skod", "zvere skody" },
            "Škody způsobené zvěří evidují řádní členové."),
        new("nastenka", "Nástěnka", "nastenka", Access.Any,
            new[] { "nastenk", "oznameni", "vzkaz" },
            "Na nástěnce jsou oznámení spolku. Vidí ji všichni přihlášení."),
        new("dokumenty", "Dokumenty", "dokumenty", Access.FullMember,
            new[] { "dokument", "predpis", "formular" },
            "Dokumenty spolku vidí řádní členové."),
        new("brigady", "Brigády", "brigady", Access.FullMember,
            new[] { "brigadnick", "odpracovan", "hodiny brigad" },
            "Odpracované brigádnické hodiny vidí řádní členové."),
        new("pokladna", "Pokladna", "pokladna", Access.Staff,
            new[] { "pokladn", "prispevk", "platb", "financ", "penize" },
            "Pokladnu a členské příspěvky vidí jen výbor."),
        new("povolenky", "Povolenky hostů", "povolenky", Access.Staff,
            new[] { "povolenk", "host" },
            "Povolenky hostů spravuje výbor."),
        new("doby", "Doby lovu", "administrace/doby-lovu", Access.Manage,
            new[] { "doby lovu", "zakon o mysliv", "lovne doby", "doba lovu" },
            "Doby lovu podle zákona o myslivosti jsou v části Honitba → Legislativa → Zákon o myslivosti. Vidí je hospodář, předseda a administrátor."),
        new("normovana", "Normovaná zvěř", "administrace/zver-normovana", Access.Manage,
            new[] { "normovan" },
            "Normovanou zvěř (druhy s plánem odlovu) vybírá hospodář v části Hospodaření → Zvěř → Zvěř v honitbě (záložka Výběr zvěře, tlačítko Přenést do honitby). Předseda ji jen vidí."),
        new("nenormovana", "Nenormovaná zvěř", "administrace/zver-nenormovana", Access.Manage,
            new[] { "nenormovan" },
            "Nenormovanou zvěř vybírá hospodář v části Hospodaření → Zvěř → Zvěř v honitbě (záložka Výběr zvěře, tlačítko Přenést do honitby). Předseda ji jen vidí."),
        new("ciselniky", "Číselníky", "administrace/ciselniky", Access.Manage,
            new[] { "ciselnik" },
            "Číselníky (typy akcí, místa srazu, typy bodů zájmu a další popisky) upravuje hospodář, předseda nebo administrátor v Administraci → Číselníky; každý číselník má vlastní záložku."),
        new("nastaveni", "Nastavení honitby", "honitba/nastaveni", Access.Manage,
            new[] { "nastaveni", "parametry honitby" },
            "Nastavení honitby (název, hranice, kontakty) mění hospodář, předseda nebo administrátor."),
        new("zaloha", "Záloha", "zaloha", Access.Any,
            new[] { "zalohu", "zaloha", "zalohy", "zalohovat", "backup", "obnovit data" },
            "V části Záloha se stahuje záloha dat spolku a obnovuje se z ní."),
    };

    internal static readonly string[] AddWords =
        { "pridat", "pridej", "pridam", "pridani", "novy", "nova", "nove", "noveho", "zapsat", "zapis", "zapiš", "vytvor", "vytvorit", "zalozit", "zaloz", "naplanuj", "naplanovat" };

    private static readonly string[] QuestionWords =
        { "jak ", "kde ", "kdo ", "proc ", "vysvetli", "co je ", "co znamena", "kam ", "muzu", "smim ", "mam pravo", "?" };

    public static DianaReply Interpret(string? text, MemberRole role, DateTime now)
    {
        var original = (text ?? "").Trim();
        if (original.Length == 0) return new DianaReply("Napište mi, co potřebujete. Třeba „nová akce naháňka v sobotu“ nebo „kde najdu mapu“.");

        var folded = Fold(original);
        var padded = folded + " ";
        var question = QuestionWords.Any(w => padded.Contains(w));
        var add = AddWords.Any(w => ContainsWord(folded, Fold(w)));

        if (IsGreeting(folded)) return Help(role, "Dobrý den, jsem Diana.");

        if (padded.Contains("co umis") || padded.Contains("napoved") || folded == "help" || padded.Contains("s cim pomuzes") || padded.Contains("co dokazes"))
            return Help(role, null);

        var target = FindTarget(folded, add);
        if (target is null) return Help(role, "Tomu zatím nerozumím.");

        var wantsAdd = add && target.Add is not null && (target.AddKeywords ?? target.Keywords).Any(k => folded.Contains(k));

        if (wantsAdd && !question)
        {
            if (!Allowed(target.Add!.Value, role))
                return DeniedAdd(target, target.Add!.Value, role);
            var url = BuildAddUrl(target, original, folded, now);
            return new DianaReply($"Otevírám formulář: {AddTitle(target)}." + PrefillNote(url), url, Go: true);
        }

        if (!Allowed(target.View, role)) return Denied(target, role);

        if (question && !target.GoOnQuestion)
            return new DianaReply(target.Explain, target.Path, Go: false, LinkText: $"Otevřít: {target.Title}");

        return new DianaReply($"Otevírám stránku „{target.Title}“.", target.Path, Go: true);
    }

    private static Target? FindTarget(string folded, bool add)
    {
        Target? best = null;
        var bestScore = 0;
        foreach (var t in Targets)
        {
            var keys = add && t.AddKeywords is not null ? t.Keywords.Concat(t.AddKeywords) : t.Keywords;
            var score = keys.Where(k => folded.Contains(k)).Select(k => k.Length).DefaultIfEmpty(0).Max();
            if (score > bestScore) { best = t; bestScore = score; }
        }
        return best;
    }

    private static bool Allowed(Access a, MemberRole r) => a switch
    {
        Access.Any => true,
        Access.FullMember => Policies.IsFullMember(r),
        Access.MapView => Policies.IsMapViewer(r),
        Access.Staff => Policies.IsStaff(r),
        Access.Manage => Policies.IsManage(r),
        _ => false,
    };

    private static string Who(Access a) => a switch
    {
        Access.Manage => "hospodář, předseda nebo administrátor",
        Access.Staff => "člen výboru (hospodář, předseda, pokladník nebo administrátor)",
        Access.FullMember => "řádný člen (ne host, honec ani adept)",
        Access.MapView => "člen, honec, adept nebo host",
        _ => "každý přihlášený",
    };

    private static DianaReply Denied(Target t, MemberRole role) =>
        new($"Stránku „{t.Title}“ smí otevřít jen {Who(t.View)}. Vy máte roli {role.Cz()}, takže pro vás není dostupná. {t.Explain}");

    private static DianaReply DeniedAdd(Target t, Access needed, MemberRole role)
    {
        var title = AddTitle(t);
        var message = $"{char.ToUpper(title[0])}{title[1..]} smí zakládat jen {Who(needed)}. Vy máte roli {role.Cz()}. {t.Explain}";
        return Allowed(t.View, role)
            ? new DianaReply(message, t.Path, Go: false, LinkText: $"Otevřít: {t.Title}")
            : new DianaReply(message);
    }

    private static string AddTitle(Target t) => t.Key switch
    {
        "akce" => "nová akce",
        "ulovky" => "zápis úlovku",
        "honitba" => "nový bod zájmu",
        "clenove" => "nový člen",
        _ => t.Title,
    };

    private static string PrefillNote(string url) =>
        url.Contains('&') ? " Předvyplnila jsem, co jste napsal(a); zbytek doplňte a uložte." : " Vyplňte ho a uložte.";

    private static DianaReply Help(MemberRole role, string? intro)
    {
        var views = Targets.Where(t => Allowed(t.View, role) && t.Key != "home").Select(t => t.Title.ToLowerInvariant());
        var adds = Targets.Where(t => t.Add is { } a && Allowed(a, role)).Select(t => AddTitle(t));
        var sb = new StringBuilder();
        if (intro is not null) sb.Append(intro).Append(' ');
        sb.Append($"Podle vaší role ({role.Cz()}) vám umím otevřít: ").Append(string.Join(", ", views)).Append('.');
        var addList = string.Join(", ", adds);
        if (addList.Length > 0) sb.Append(" Umím také otevřít a předvyplnit formulář: ").Append(addList).Append('.');
        sb.Append(" Zkuste třeba: „nová akce naháňka v sobotu v 8:00 místo Černý les“, „přidat člena Jan Novák jan@example.cz“ nebo „co dnes smím lovit?“. Odpovím i na dotazy nad daty spolku: „kolik jsme letos ulovili srnců?“, „jak jsme na tom s plánem odlovu?“, „kdy je nejbližší akce?“, „kdo přijde na naháňku?“ nebo „kolik hodin brigád mám?“.");
        if (Policies.IsHospodar(role))
            sb.Append(" Jako hospodáři vám zvěř vyřídím i přímo: „vlož zajíce do honitby“ (doptám se, zda Normovaná, nebo Nenormovaná), „vlož srnce do plánu lovu 12 kusů“ nebo „vlož bažanta do plánu vypouštění 100“. Do plánu umím zapsat jakoukoli hodnotu u jakékoli zvěře (KOP, minimální, normovaný, cílový, předpokládaný, sčítaný, upravený stav, odsouhlasený lov, odchyt, vypouštění), třeba „nastav u srny cílový stav 40 a minimální stav 25“. Když něco chybí (druh, kategorie, hodnota, číslo), zeptám se.");
        return new DianaReply(sb.ToString());
    }

    private static bool IsGreeting(string f) =>
        f is "ahoj" or "dobry den" or "cau" or "nazdar" or "dobry vecer" or "zdravim" or "cus";

    internal static bool ContainsWord(string folded, string word) =>
        Regex.IsMatch(folded, @"(?<![a-z0-9])" + Regex.Escape(word));

    private static string BuildAddUrl(Target t, string original, string folded, DateTime now) => t.Key switch
    {
        "akce" => BuildEventUrl(t.AddPath!, original, folded, now),
        "clenove" => BuildMemberUrl(t.AddPath!, original, folded),
        _ => t.AddPath!,
    };

    private static string BuildEventUrl(string path, string original, string folded, DateTime now)
    {
        var q = new List<string>();

        var type = DetectEventType(folded);
        var title = ExtractTitle(original, folded);
        if (title is null && type is not null) title = type.Value.Cz();
        if (title is not null) q.Add("nazev=" + Uri.EscapeDataString(title));
        if (type is not null) q.Add("typ=" + type);

        var place = ExtractAfter(original, folded, @"(?:misto|lokalita|lokalitu|na miste|revir)\s+(?:je\s+)?", @"(?=[,;]|\s+(?:dnes|zitra|pozitri|v|ve|od|s nazvem|nazev|nazvanou)\b|$)");
        if (place is not null) q.Add("misto=" + Uri.EscapeDataString(place));

        var start = ExtractStart(folded, now);
        if (start is not null) q.Add("zacatek=" + start.Value.ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture));

        return q.Count == 0 ? path : path + "&" + string.Join("&", q);
    }

    private static string BuildMemberUrl(string path, string original, string folded)
    {
        var q = new List<string>();
        var mail = Regex.Match(original, @"[\w.+-]+@[\w-]+(\.[\w-]+)+");
        if (mail.Success) q.Add("email=" + Uri.EscapeDataString(mail.Value));

        var name = ExtractAfter(original, folded, @"(?:clena|clenku|clen|jmenem|jmeno|jmenuje se)\s+", @"(?=[,;]|\s+(?:e-?mail|email|telefon|mail)\b|\s*[\w.+-]+@|$)");
        if (name is not null)
        {
            name = Regex.Replace(name, @"^(?:jmenem|jmeno|jmenuje se|se jmenem)\s+", "", RegexOptions.IgnoreCase).Trim();
            if (name == name.ToLower(CultureInfo.GetCultureInfo("cs-CZ")))
                name = CultureInfo.GetCultureInfo("cs-CZ").TextInfo.ToTitleCase(name);
            if (name.Length > 1 && !name.Contains('@')) q.Add("jmeno=" + Uri.EscapeDataString(name));
        }

        return q.Count == 0 ? path : path + "&" + string.Join("&", q);
    }

    private static EventType? DetectEventType(string f)
    {
        if (f.Contains("nahank")) return EventType.Drive;
        if (f.Contains("brigad")) return EventType.Brigade;
        if (f.Contains("schuz")) return EventType.Meeting;
        if (f.Contains("zkousk")) return EventType.Exam;
        if (f.Contains("scitani")) return EventType.Census;
        if (f.Contains("posledni lec")) return EventType.PosledniLec;
        if (f.Contains("ples") || f.Contains("sky ples")) return EventType.MyslivecSkyPles;
        if (f.Contains("spolecny lov") || Regex.IsMatch(f, @"(?<![a-z])lov(?![a-z])")) return EventType.Hunt;
        return null;
    }

    private static string? ExtractTitle(string original, string folded)
    {
        var quoted = Regex.Match(original, "[\"„“”'‚‘’»«](.+?)[\"“”'‘’»«]");
        if (quoted.Success && quoted.Groups[1].Value.Trim().Length > 0) return quoted.Groups[1].Value.Trim();
        return ExtractAfter(original, folded, @"(?:s nazvem|nazvanou|nazvana|nazvany|nazev|pojmenovanou|jmenuje se)\s+", @"(?=[,;]|\s+(?:dnes|zitra|pozitri|v|ve|od|misto|lokalita|na miste)\b|$)");
    }

    /// <summary>Najde v „složeném“ textu (bez diakritiky) shodu a vrátí odpovídající úsek původního textu, kterého je stejná délka.</summary>
    private static string? ExtractAfter(string original, string folded, string prefixPattern, string stopPattern)
    {
        var m = Regex.Match(folded, prefixPattern + "(.+?)" + stopPattern, RegexOptions.None, TimeSpan.FromMilliseconds(200));
        if (!m.Success) return null;
        var g = m.Groups[1];
        var value = original.Substring(g.Index, g.Length).Trim(' ', '.', ',', ';', ':');
        return value.Length == 0 ? null : value;
    }

    private static DateTime? ExtractStart(string f, DateTime now)
    {
        DateTime? date = null;
        var today = now.Date;

        var dm = Regex.Match(f, @"(?<!\d)(\d{1,2})\.\s?(\d{1,2})\.(?:\s?(\d{4}))?");
        if (dm.Success && int.TryParse(dm.Groups[1].Value, out var d) && int.TryParse(dm.Groups[2].Value, out var mo))
        {
            var year = dm.Groups[3].Success ? int.Parse(dm.Groups[3].Value) : today.Year;
            if (mo is >= 1 and <= 12 && d >= 1 && d <= DateTime.DaysInMonth(year, mo))
            {
                var candidate = new DateTime(year, mo, d);
                if (!dm.Groups[3].Success && candidate < today && d <= DateTime.DaysInMonth(year + 1, mo)) candidate = candidate.AddYears(1);
                date = candidate;
            }
        }

        if (date is null)
        {
            if (Regex.IsMatch(f, @"\bpozitri\b")) date = today.AddDays(2);
            else if (Regex.IsMatch(f, @"\bzitra\b")) date = today.AddDays(1);
            else if (Regex.IsMatch(f, @"\bdnes\b")) date = today;
            else
            {
                (string Stem, DayOfWeek Day)[] days =
                {
                    ("pondel", DayOfWeek.Monday), ("uter", DayOfWeek.Tuesday), ("stred", DayOfWeek.Wednesday), ("ctvrt", DayOfWeek.Thursday),
                    ("patek", DayOfWeek.Friday), ("pate", DayOfWeek.Friday), ("sobot", DayOfWeek.Saturday), ("nedel", DayOfWeek.Sunday),
                };
                foreach (var (stem, day) in days)
                {
                    if (!Regex.IsMatch(f, @"\b(?:v|ve|na)\s+" + stem)) continue;
                    var diff = ((int)day - (int)today.DayOfWeek + 7) % 7;
                    date = today.AddDays(diff == 0 ? 7 : diff);
                    break;
                }
            }
        }

        TimeSpan? time = null;
        var tm = Regex.Match(f, @"(?<!\d)(\d{1,2}):(\d{2})(?!\d)");
        if (tm.Success && int.Parse(tm.Groups[1].Value) < 24 && int.Parse(tm.Groups[2].Value) < 60)
            time = new TimeSpan(int.Parse(tm.Groups[1].Value), int.Parse(tm.Groups[2].Value), 0);
        else
        {
            var hm = Regex.Match(f, @"(?<![\d.:])(\d{1,2})\s*(?:hod|h)\b");
            if (hm.Success && int.Parse(hm.Groups[1].Value) < 24) time = new TimeSpan(int.Parse(hm.Groups[1].Value), 0, 0);
        }

        if (date is null && time is null) return null;
        return (date ?? today) + (time ?? TimeSpan.FromHours(8));
    }

    /// <summary>Malá písmena bez diakritiky; znak po znaku, takže délka i pozice odpovídají původnímu textu.</summary>
    internal static string Fold(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var ch in s)
        {
            if (char.IsSurrogate(ch)) { sb.Append(ch); continue; }
            var d = ch.ToString().Normalize(NormalizationForm.FormD);
            sb.Append(char.ToLowerInvariant(d.Length > 0 ? d[0] : ch));
        }
        return sb.ToString();
    }
}
