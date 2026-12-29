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
    private enum Access { Any, FullMember, MapView, Staff, Manage, Hospodar }

    /// <summary>WebOnly = stránka je jen ve webové aplikaci; MobilePath = jiná adresa téže stránky v mobilní aplikaci.</summary>
    private sealed record Target(
        string Key, string Title, string Path, Access View, string[] Keywords, string Explain,
        Access? Add = null, string? AddPath = null, string[]? AddKeywords = null, bool GoOnQuestion = false,
        bool WebOnly = false, string? MobilePath = null);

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
            new[] { "ulov", "denik", "uloveno", "zapsat uloven", "vyfot", "fotk", "fotograf", "stitek", "listek o puvodu", "zadank", "trofej" },
            "V loveckém deníku jsou úlovky a plnění plánu odlovu. Úlovek zapisuje každý řádný člen sám za sebe, hospodář může upravit všechny. U úlovku je ikona fotoaparátu s fotografiemi (v mobilu tlačítko „Vyfotit úlovek“, které rovnou předá i GPS, na webu „Přiložit fotografii“) a na webu tisk štítku k trofeji, lístku o původu zvěře a veterinární žádanky.",
            Access.FullMember, "ulovky?pridat=1", new[] { "ulov" }),
        new("mapa", "Mapa honitby", "honitba/mapa", Access.MapView,
            new[] { "mapa", "mapu", "mapy", "hranic", "gps", "kde jsem", "sdileni polohy", "sdilet polohu", "sdilej polohu", "kdo je v honitbe", "chat", "livechat" },
            "Mapa honitby ukazuje hranice honitby a vaši polohu; mimo honitbu ukáže, jak daleko od ní jste. Na webu je na mapě i sdílení polohy lovců (barvy, trasy, radar), chat s ostatními a zahájení akce, při které všichni sdílejí polohu. Mapu vidí členové, honci a adepti.",
            MobilePath: "mapa"),
        new("lece", "Leče", "honitba/lece", Access.FullMember,
            new[] { "lece", "leci", "editor lece", "zastoupeni pozemku" },
            "Leče (obrys na mapě s přepočtem rozlohy a zastoupením pozemků: pole, les, voda, ostatní) vidí řádní členové. Zakládat a upravovat je smí hospodář, předseda nebo administrátor.",
            Access.Manage, "honitba/lece?pridat=1", new[] { "lec", "lece", "leci" }, WebOnly: true),
        new("plomby", "Přehled plomb", "plomby", Access.FullMember,
            new[] { "plomb" },
            "Plomby (číselné značky k označení ulovené zvěře) vidí řádní členové, evidovat je smí hospodář, předseda nebo administrátor. Plomba je použitá, jakmile její číslo zapíšete u úlovku v loveckém deníku.",
            Access.Manage, "plomby?pridat=1", new[] { "plomb" }, WebOnly: true),
        new("plomby-vyuzite", "Seznam využitých plomb", "plomby/vyuzite", Access.FullMember,
            new[] { "vyuzite plomb", "vyuzitych plomb", "vyuzit plomb" },
            "Seznam využitých plomb je formulář pro hlášení; vidí ho řádní členové.",
            WebOnly: true),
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
            "Krmení a solení (kde, čím a kolik kg) vidí a zapisuje každý řádný člen; mazat smí hospodář, předseda nebo administrátor.",
            Access.FullMember, "krmeni?pridat=1", new[] { "krmen", "solen" }, WebOnly: true),
        new("stavy", "Stavy zvěře", "stavy-zvere", Access.FullMember,
            new[] { "stav zvere", "stavy zvere", "sciteni zvere", "pocty zvere", "jarni stav", "stavy" },
            "Stavy zvěře (jarní, podzimní a sčítání) vidí řádní členové; zapisovat a upravovat je smí hospodář, předseda nebo administrátor.",
            Access.Manage, "stavy-zvere?pridat=1", new[] { "stav zvere", "stavy zvere", "jarni stav", "pocty zvere" }, WebOnly: true),
        new("uhyn", "Uhynulá zvěř", "uhyn", Access.FullMember,
            new[] { "uhyn", "nalez", "padla zver", "uhynul" },
            "Uhynulou zvěř (nález, příčina úhynu, poloha, hlášení veterináři) zapisuje každý řádný člen; mazat smí hospodář, předseda nebo administrátor.",
            Access.FullMember, "uhyn?pridat=1", new[] { "uhyn", "nalez", "uhynul" }, WebOnly: true),
        new("skody", "Škody zvěří", "skody", Access.FullMember,
            new[] { "skod", "zvere skody" },
            "Škody způsobené zvěří (vlastník, katastrální území a parcela, výše škody, stav vyřízení) vidí řádní členové; evidovat je smí hospodář, předseda nebo administrátor.",
            Access.Manage, "skody?pridat=1", new[] { "skod" }, WebOnly: true),
        new("rezervace", "Rezervace zařízení", "rezervace", Access.FullMember,
            new[] { "rezervac", "rezervov" },
            "Rezervace zařízení (posed, krmelec…) na den a část dne vidí a zakládá každý řádný člen; stejné místo nelze zarezervovat dvakrát.",
            Access.FullMember, "rezervace?pridat=1", new[] { "rezervac", "rezervov" }, WebOnly: true),
        new("kniha", "Kniha návštěv", "kniha-navstev", Access.FullMember,
            new[] { "kniha navstev", "knihu navstev", "navstev" },
            "Do knihy návštěv zapisuje každý řádný člen, kdo honitbu navštívil (hosté, spolupracovníci, kontroly); mazat smí hospodář, předseda nebo administrátor.",
            Access.FullMember, "kniha-navstev?pridat=1", new[] { "navstev" }, WebOnly: true),
        new("nastenka", "Nástěnka", "nastenka", Access.Any,
            new[] { "nastenk", "oznameni", "vzkaz" },
            "Na nástěnce jsou oznámení spolku (připnutá nahoře). Vidí ji všichni přihlášení, psát na ni smí hospodář, předseda nebo administrátor.",
            Access.Manage, "nastenka?pridat=1", new[] { "nastenk", "oznameni" }, WebOnly: true),
        new("dokumenty", "Dokumenty", "dokumenty", Access.FullMember,
            new[] { "dokument", "predpis", "formular" },
            "Dokumenty spolku (stanovy, zápisy, povolení; zatím jako odkazy) vidí řádní členové, přidávat je smí hospodář, předseda nebo administrátor.",
            Access.Manage, "dokumenty?pridat=1", new[] { "dokument" }, WebOnly: true),
        new("brigady", "Brigády", "brigady", Access.FullMember,
            new[] { "brigadnick", "odpracovan", "hodiny brigad", "zapsat brigad", "zapis brigad", "brigady" },
            "Odpracované brigádnické hodiny vidí řádní členové, zapisovat je smí hospodář, předseda nebo administrátor.",
            Access.Manage, "brigady?pridat=1", new[] { "odpracovan", "hodiny brigad", "zapsat brigad", "zapis brigad" }, WebOnly: true),
        new("pokladna", "Pokladna", "pokladna", Access.Staff,
            new[] { "pokladn", "prispevk", "platb", "financ", "penize", "doklad", "prijmy", "vydaje" },
            "Pokladnu (příjmy a výdaje, členské příspěvky) vidí a zapisuje jen výbor.",
            Access.Staff, "pokladna?pridat=1", new[] { "pokladn", "doklad", "prijem", "vydaj" }, WebOnly: true),
        new("povolenky", "Povolenky hostů", "povolenky", Access.Staff,
            new[] { "povolenk", "host" },
            "Povolenky hostů (platnost, rozsah, poplatek) vidí výbor, vystavovat je smí hospodář, předseda nebo administrátor. Povolenku lze vytisknout jako kartu.",
            Access.Manage, "povolenky?pridat=1", new[] { "povolenk" }, WebOnly: true),
        new("zver", "Zvěř v honitbě", "hospodareni/zver", Access.Manage,
            new[] { "zver v honitbe", "vyber zvere", "druhy zvere", "katalog zvere", "zaradit zver", "prenest do honitby" },
            "Zvěř v honitbě má záložky Druhy v honitbě (klasifikace), Výběr zvěře a Normovaná / Nenormovaná. Zařazovat zvěř smí jen hospodář, předseda ji vidí. Hospodáři to vyřídím přímo: „vlož zajíce do honitby“ nebo víc druhů najednou „chci do honitby přidat zvěř – prase, srnec“.",
            WebOnly: true),
        new("plany", "Plán chovu a lovu", "hospodareni/plany", Access.Manage,
            new[] { "plan chovu", "plany chovu", "plan chovu a lovu" },
            "Plán chovu a lovu (podklad pro tiskopisy Mysl 1–3) upravuje hospodář, předseda nebo administrátor. Hospodáři zapíšu hodnoty přímo: „nastav u srny cílový stav 40“, „vlož srnce do plánu lovu 12 kusů“.",
            WebOnly: true),
        new("hlaseni", "Měsíční hlášení", "hospodareni/mesicni-hlaseni", Access.Manage,
            new[] { "mesicni hlaseni", "hlaseni", "mysl 8" },
            "Měsíční hlášení o lovu (Mysl 8, do 5. dne následujícího měsíce) se plní z úlovků; připravuje ho hospodář, předseda nebo administrátor. Nic se samo neodesílá.",
            WebOnly: true),
        new("tiskopisy", "Tiskopisy", "hospodareni/tiskopisy", Access.Manage,
            new[] { "tiskopis", "mysl 1", "mysl 2", "mysl 3", "mysl 4", "mysl 5", "mysl 6", "mysl 7" },
            "Tiskopisy Mysl 1–8 jsou v Hospodaření → Tiskopisy. Mysl 1, 2, 3 a 8 aplikace vyplní z plánu a úlovků, u Mysl 4–7 jen titulní stranu. Vyplněný tiskopis je pracovní podklad, nic se neodesílá.",
            WebOnly: true),
        new("honitby", "Honitby", "administrace/honitby", Access.Hospodar,
            new[] { "honiteb", "katalog honiteb", "prepnout honitbu", "zmenit honitbu" },
            "Správa a přepínání honiteb je v Administraci → Honitby; smí ji administrátor.",
            WebOnly: true),
        new("doby", "Doby lovu", "administrace/doby-lovu", Access.Manage,
            new[] { "doby lovu", "zakon o mysliv", "lovne doby", "doba lovu" },
            "Doby lovu podle zákona o myslivosti jsou v části Honitba → Legislativa → Zákon o myslivosti. Vidí je hospodář, předseda a administrátor.",
            WebOnly: true),
        new("normovana", "Normovaná zvěř", "administrace/zver-normovana", Access.Manage,
            new[] { "normovan" },
            "Normovanou zvěř (druhy s plánem odlovu) vybírá hospodář v části Hospodaření → Zvěř → Zvěř v honitbě (záložka Výběr zvěře, tlačítko Přenést do honitby). Předseda ji jen vidí.",
            WebOnly: true),
        new("nenormovana", "Nenormovaná zvěř", "administrace/zver-nenormovana", Access.Manage,
            new[] { "nenormovan" },
            "Nenormovanou zvěř vybírá hospodář v části Hospodaření → Zvěř → Zvěř v honitbě (záložka Výběr zvěře, tlačítko Přenést do honitby). Předseda ji jen vidí.",
            WebOnly: true),
        new("ciselniky", "Číselníky", "administrace/ciselniky", Access.Manage,
            new[] { "ciselnik" },
            "Číselníky (typy akcí, místa srazu, typy bodů zájmu a další popisky) upravuje hospodář, předseda nebo administrátor v Administraci → Číselníky; každý číselník má vlastní záložku.",
            WebOnly: true),
        new("nastaveni", "Nastavení honitby", "honitba/nastaveni", Access.Manage,
            new[] { "nastaveni", "parametry honitby" },
            "Nastavení honitby (název, hranice, kontakty) mění hospodář, předseda nebo administrátor.",
            WebOnly: true),
        new("zaloha", "Záloha", "zaloha", Access.Any,
            new[] { "zalohu", "zaloha", "zalohy", "zalohovat", "backup", "obnovit data" },
            "V části Záloha se stahuje záloha dat spolku a obnovuje se z ní.",
            WebOnly: true),
    };

    internal static readonly string[] AddWords =
        { "pridat", "pridej", "pridam", "pridani", "novy", "nova", "nove", "noveho", "zapsat", "zapis", "zapiš", "vytvor", "vytvorit", "zalozit", "zaloz", "naplanuj", "naplanovat" };

    private static readonly string[] QuestionWords =
        { "jak ", "kde ", "kdo ", "proc ", "vysvetli", "co je ", "co znamena", "kam ", "muzu", "smim ", "mam pravo", "?" };

    /// <summary>Web = webová aplikace (v mobilní je jen přehled, akce, úlovky, body zájmu, členové a mapa).</summary>
    public static DianaReply Interpret(string? text, MemberRole role, DateTime now, bool web = true)
    {
        var original = (text ?? "").Trim();
        if (original.Length == 0) return new DianaReply("Napište mi, co potřebujete. Třeba „nová akce naháňka v sobotu“ nebo „kde najdu mapu“.");

        var folded = Fold(original);
        var padded = folded + " ";
        var question = QuestionWords.Any(w => padded.Contains(w));
        var add = AddWords.Any(w => ContainsWord(folded, Fold(w)));

        if (IsGreeting(folded)) return Help(role, "Dobrý den, jsem Diana.", web);

        if (padded.Contains("co umis") || padded.Contains("napoved") || folded == "help" || padded.Contains("s cim pomuzes") || padded.Contains("co dokazes") || padded.Contains("co vsechno"))
            return Help(role, null, web);

        var target = FindTarget(folded, add);
        if (target is null) return Help(role, "Tomu zatím nerozumím.", web);

        if (!web && target.WebOnly) return WebOnlyReply(target, role);
        if (!web && target.MobilePath is not null) target = target with { Path = target.MobilePath };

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

    private static DianaReply WebOnlyReply(Target t, MemberRole role) =>
        new($"„{t.Title}“ je jen ve webové aplikaci (v prohlížeči). V mobilní aplikaci jsou přehled, akce, lovecký deník, body zájmu, mapa a členové podle vaší role ({role.Cz()}). {t.Explain}");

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
        Access.Hospodar => Policies.IsHospodar(r),
        _ => false,
    };

    private static string Who(Access a) => a switch
    {
        Access.Manage => "hospodář, předseda nebo administrátor",
        Access.Staff => "člen výboru (hospodář, předseda, pokladník nebo administrátor)",
        Access.FullMember => "řádný člen (ne host, honec ani adept)",
        Access.MapView => "člen, honec, adept nebo host",
        Access.Hospodar => "hospodář nebo administrátor",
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
        "lece" => "nová leč",
        "plomby" => "nová plomba",
        "krmeni" => "zápis krmení nebo solení",
        "stavy" => "zápis stavu zvěře",
        "uhyn" => "zápis uhynulé zvěře",
        "skody" => "nová škoda zvěří",
        "rezervace" => "nová rezervace zařízení",
        "kniha" => "zápis do knihy návštěv",
        "nastenka" => "nové oznámení na nástěnce",
        "dokumenty" => "nový dokument",
        "brigady" => "zápis brigády",
        "pokladna" => "nový pokladní zápis",
        "povolenky" => "nová povolenka hosta",
        _ => t.Title,
    };

    private static string PrefillNote(string url) =>
        url.Contains('&') ? " Předvyplnila jsem, co jste napsal(a); zbytek doplňte a uložte." : " Vyplňte ho a uložte.";

    private static DianaReply Help(MemberRole role, string? intro, bool web = true)
    {
        var views = Targets.Where(t => (web || !t.WebOnly) && Allowed(t.View, role) && t.Key != "home").Select(t => t.Title.ToLowerInvariant());
        var adds = Targets.Where(t => (web || !t.WebOnly) && t.Add is { } a && Allowed(a, role)).Select(t => AddTitle(t));
        var sb = new StringBuilder();
        if (intro is not null) sb.Append(intro).Append(' ');
        sb.Append($"Podle vaší role ({role.Cz()}) vám umím otevřít: ").Append(string.Join(", ", views)).Append('.');
        var addList = string.Join(", ", adds);
        if (addList.Length > 0) sb.Append(" Umím také otevřít a předvyplnit formulář: ").Append(addList).Append('.');
        sb.Append(" Zkuste třeba: „nová akce naháňka v sobotu v 8:00 místo Černý les“, „přidat člena Jan Novák jan@example.cz“ nebo „co dnes smím lovit?“.");
        sb.Append(" Odpovím i na dotazy nad daty spolku: „kolik jsme letos ulovili srnců?“, „jak jsme na tom s plánem odlovu?“, „kdy je nejbližší akce?“, „kdo přijde na naháňku?“ nebo „kolik hodin brigád mám?“");
        if (web)
            sb.Append(", „kdy se smí lovit srnec?“, „kolik je volných plomb?“, „co je na nástěnce?“, „jaké máme škody?“, „kolik nám zbylo v pokladně?“ nebo „komu končí zbrojní průkaz?“ (podle vaší role).");
        else sb.Append('.');
        sb.Append(" Potvrdím i vaši účast: „přijdu na nejbližší akci“, „nepřijdu na naháňku“ nebo „možná přijdu“.");
        if (!web) sb.Append(" Další moduly (krmení, škody, pokladna, plány, tiskopisy…) jsou jen ve webové aplikaci.");
        if (web && Policies.IsHospodar(role))
            sb.Append(" Jako hospodáři vám zvěř vyřídím i přímo: „vlož zajíce do honitby“ (doptám se, zda Normovaná, nebo Nenormovaná; můžete uvést i víc druhů najednou: „chci do honitby přidat zvěř – prase, srnec“), „vlož srnce do plánu lovu 12 kusů“ nebo „vlož bažanta do plánu vypouštění 100“. Do plánu umím zapsat jakoukoli hodnotu u jakékoli zvěře (KOP, minimální, normovaný, cílový, předpokládaný, sčítaný, upravený stav, odsouhlasený lov, odchyt, vypouštění), třeba „nastav u srny cílový stav 40 a minimální stav 25“. Když něco chybí (druh, kategorie, hodnota, číslo), zeptám se.");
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
