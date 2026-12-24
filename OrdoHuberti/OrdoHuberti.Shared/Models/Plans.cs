using System.Globalization;

namespace OrdoHuberti.Shared.Models;

public enum PlanParameterKind { DayMonth = 1, Date = 2, Days = 3, Percent = 4 }

/// <summary>Položka číselníku Lhůty a parametry plánování: data, lhůty a prahové hodnoty, ze kterých vychází plány. Spravuje se v Administraci → Číselníky.</summary>
public class PlanParameter : TenantEntity
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public PlanParameterKind Kind { get; set; }
    /// <summary>Opakující se datum (každý rok): den a měsíc.</summary>
    public int? Day { get; set; }
    public int? Month { get; set; }
    /// <summary>Pevné datum (např. začátek povinnosti vkládat plány do ISEM).</summary>
    public DateOnly? Date { get; set; }
    /// <summary>Počet dnů nebo procento.</summary>
    public decimal? Number { get; set; }
    public int SortOrder { get; set; }
    public string? Note { get; set; }

    public string ValueText => Kind switch
    {
        PlanParameterKind.DayMonth => Day is null || Month is null ? "—" : $"{Day}. {Month}.",
        PlanParameterKind.Date => Date is null ? "—" : Date.Value.ToString("d. M. yyyy", CultureInfo.GetCultureInfo("cs-CZ")),
        PlanParameterKind.Days => Number is null ? "—" : $"{Number:0.##} dní",
        PlanParameterKind.Percent => Number is null ? "—" : $"{Number:0.##} %",
        _ => "—",
    };

    public static string KindName(PlanParameterKind kind) => kind switch
    {
        PlanParameterKind.DayMonth => "Datum (den a měsíc každý rok)",
        PlanParameterKind.Date => "Pevné datum",
        PlanParameterKind.Days => "Počet dnů",
        PlanParameterKind.Percent => "Procento",
        _ => "",
    };
}

/// <summary>Kódy parametrů plánování; hodnoty (data, lhůty) jsou v číselníku, ne v kódu.</summary>
public static class PlanParameterCodes
{
    public const string HuntYearStart = "HuntYearStart";
    public const string HuntYearEnd = "HuntYearEnd";
    public const string HuntYearSpecialStart = "HuntYearSpecialStart";
    public const string HuntYearSpecialEnd = "HuntYearSpecialEnd";
    public const string SpringCountDay = "SpringCountDay";
    public const string Wave1 = "Wave1";
    public const string Wave2 = "Wave2";
    public const string CountSendDays = "CountSendDays";
    public const string HolderDocsDays = "HolderDocsDays";
    public const string IsemFrom = "IsemFrom";
    public const string IsemHolderDays = "IsemHolderDays";
    public const string IdealClass1 = "IdealClass1";
    public const string IdealClass2 = "IdealClass2";
    public const string IdealClass3 = "IdealClass3";
}

/// <summary>Čtení lhůt a parametrů plánování z číselníku.</summary>
public sealed class PlanCalendar
{
    private readonly Dictionary<string, PlanParameter> _items;

    public PlanCalendar(IEnumerable<PlanParameter> items) =>
        _items = items.Where(p => !p.IsDeleted).GroupBy(p => p.Code).ToDictionary(g => g.Key, g => g.First());

    public static PlanCalendar Empty { get; } = new([]);

    public PlanParameter? Get(string code) => _items.GetValueOrDefault(code);

    /// <summary>Opakující se datum pro daný rok; neexistující den (např. 31. 4.) se zkrátí na poslední den měsíce.</summary>
    public DateOnly? DayMonth(string code, int year)
    {
        if (Get(code) is not { Day: { } d, Month: { } m } || m is < 1 or > 12 || d < 1) return null;
        return new DateOnly(year, m, Math.Min(d, DateTime.DaysInMonth(year, m)));
    }

    public DateOnly? FixedDate(string code) => Get(code)?.Date;

    public decimal? Number(string code) => Get(code)?.Number;

    public int? Days(string code) => Number(code) is { } n ? (int)Math.Round(n) : null;

    /// <summary>Hospodářský rok začíná v roce <paramref name="year"/> a končí v následujícím roce.</summary>
    public DateOnly? HuntYearStart(int year) => DayMonth(PlanParameterCodes.HuntYearStart, year);

    public DateOnly? HuntYearEnd(int year) => DayMonth(PlanParameterCodes.HuntYearEnd, year + 1);

    /// <summary>Termín zpracování části plánu v roce zahájení hospodářského roku.</summary>
    public DateOnly? Deadline(string code, int year) => DayMonth(code, year);

    /// <summary>Plán odevzdaný v uvedený den se vkládá do systému ISEM.</summary>
    public bool IsemApplies(DateOnly date) => FixedDate(PlanParameterCodes.IsemFrom) is { } from && date >= from;

    /// <summary>Hospodářský rok, pro který se plán právě zpracovává: do posledního termínu plánu aktuální rok, potom příští.</summary>
    public int SuggestedPlanYear(DateOnly today)
    {
        var last = new[] { PlanParameterCodes.Wave1, PlanParameterCodes.Wave2 }
            .Select(c => Deadline(c, today.Year)).Where(d => d is not null).Max();
        return last is { } d && today > d ? today.Year + 1 : today.Year;
    }
}

public enum PlanStatus { Draft = 1, SentToHolder = 2, Agreed = 3, Submitted = 4 }

public enum HolderOpinion { None = 0, Agree = 1, Disagree = 2 }

/// <summary>Plán mysliveckého hospodaření na hospodářský rok (vyhláška č. 553/2004 Sb.). Jednotlivé řádky jsou v HuntPlanLine.</summary>
public class HuntPlan : TenantEntity
{
    /// <summary>Rok začátku hospodářského roku (2026 = hospodářský rok 2026/2027).</summary>
    public int YearFrom { get; set; }
    public PlanStatus Status { get; set; } = PlanStatus.Draft;
    public DateOnly? HolderSentOn { get; set; }
    public HolderOpinion Opinion { get; set; }
    public DateOnly? SubmittedOn { get; set; }
    public DateOnly? CountSentOn { get; set; }
    public DateOnly? HolderDocsOn { get; set; }
    public int Attachments { get; set; }
    public string? Note { get; set; }

    public string YearText => $"{YearFrom}/{YearFrom + 1}";
}

/// <summary>Řádek plánu chovu a lovu: jedna kategorie zvěře (u samců spárkaté zvěře po věkových třídách) a hodnoty řádků A–N z tiskopisů Mysl 1 až 3.</summary>
public class HuntPlanLine : TenantEntity
{
    public Guid PlanId { get; set; }
    /// <summary>Řádek seznamu zvěře (GameSeason).</summary>
    public Guid GameId { get; set; }
    /// <summary>Věková třída samců 1–3, jinak 0.</summary>
    public int AgeClass { get; set; }
    /// <summary>Zvěř přidaná jen kvůli vypouštění (není v Normovaná ani Nenormovaná).</summary>
    public bool IsRelease { get; set; }

    public decimal? Kop { get; set; }
    public int? Min { get; set; }
    public int? Norm { get; set; }
    public int? Target { get; set; }
    public int? Predicted { get; set; }
    public int? Counted { get; set; }
    public int? Adjusted { get; set; }
    public int? Increase { get; set; }
    public int? SummerBefore { get; set; }
    public int? Proposed { get; set; }
    public int? Approved { get; set; }
    public int? Catch { get; set; }
    public int? Release { get; set; }
    public int? NextPredicted { get; set; }
    public int? LastYearHunt { get; set; }
    public int? ReportedLast { get; set; }
    public string? Note { get; set; }
}

public enum GameSex { Both, Male, Female, Young }

/// <summary>Tiskopis plánu (Mysl 1 až 8) a jeho vazba na lhůtu v číselníku.</summary>
public sealed record PlanForm(int No, string Title, string Basis, string? DeadlineCode, string File);

public static class PlanForms
{
    public static readonly IReadOnlyList<PlanForm> All =
    [
        new(1, "Plán chovu a lovu pro zvěř spárkatou", "§ 36 odst. 2 a 3 zákona č. 449/2001 Sb.", PlanParameterCodes.Wave1, "Mysl-1-Plan-chovu-a-lovu-pro-zver-sparkatou.pdf"),
        new(2, "Plán chovu a lovu pro zvěř drobnou", "§ 36 odst. 2 a 3 zákona č. 449/2001 Sb.", PlanParameterCodes.Wave2, "Mysl-2-Plan-chovu-a-lovu-pro-zver-drobnou.pdf"),
        new(3, "Plán chovu a lovu ostatních druhů zvěře", "§ 36 odst. 2 a 3 zákona č. 449/2001 Sb.", PlanParameterCodes.Wave2, "Mysl-3-Plan-chovu-a-lovu-ostatnich-druhu-zvere.pdf"),
        new(4, "Plán péče o zvěř", "§ 36 odst. 2 zákona č. 449/2001 Sb.", PlanParameterCodes.Wave1, "Mysl-4-Plan-pece-o-zver.pdf"),
        new(5, "Plán společných lovů zvěře", "§ 36 odst. 2 a § 3 zákona č. 449/2001 Sb.", PlanParameterCodes.Wave2, "Mysl-5-Plan-spolecnych-lovu-zvere.pdf"),
        new(6, "Plán počtu loveckých psů", "§ 34 odst. 2 zákona č. 449/2001 Sb.", PlanParameterCodes.Wave1, "Mysl-6-Plan-poctu-loveckych-psu.pdf"),
        new(7, "Výsledky sčítání zvěře", "§ 36 odst. 1 a 2 zákona č. 449/2001 Sb.", null, "Mysl-7-Vysledky-scitani-zvere.pdf"),
        new(8, "Měsíční hlášení o plnění plánu", "§ 36 odst. 2 a 4 zákona č. 449/2001 Sb.", null, "Mysl-8-Mesicni-hlaseni-o-plneni-planu.pdf"),
    ];

    public static PlanForm Get(int no) => All.First(f => f.No == no);

    // Druhy, které mají vlastní sloupce v tiskopisu Mysl 2; ostatní nespárkatá zvěř patří do Mysl 3.
    private static readonly string[] Form2Species = ["Zajíc polní", "Bažant obecný", "Bažant královský", "Kachna divoká", "Krocan divoký"];

    /// <summary>
    /// Tiskopis, do kterého zvěř patří: 1 spárkatá, 2 drobná zvěř s plánem chovu, 3 ostatní lovené druhy; null = zvěř bez plánu
    /// (škodící zvěř a zvěř, která není zařazena do Normovaná ani Nenormovaná).
    /// </summary>
    public static int? FormFor(GameSeason g)
    {
        if (g.IsDeleted || !(g.IsNormovana || g.IsNenormovana)) return null;
        if (g.Category == GameGroups.Sparkata) return 1;
        if (g.Category != GameGroups.Drobna) return null;
        return Form2Species.Contains(g.SpeciesName, StringComparer.OrdinalIgnoreCase) ? 2 : 3;
    }

    /// <summary>Tiskopis pro zvěř přidanou kvůli vypouštění (nezávisle na zařazení v seznamu).</summary>
    public static int? FormForRelease(GameSeason g)
    {
        if (g.IsDeleted) return null;
        if (g.Category == GameGroups.Sparkata) return 1;
        if (g.Category != GameGroups.Drobna) return null;
        return Form2Species.Contains(g.SpeciesName, StringComparer.OrdinalIgnoreCase) ? 2 : 3;
    }

    public static bool IsYoung(GameSeason g) =>
        g.AgeSexCategory?.Contains("do 2 let", StringComparison.OrdinalIgnoreCase) == true;

    public static bool HasAgeClasses(GameSeason g) =>
        g.AgeSexCategory?.Contains("věková třída", StringComparison.OrdinalIgnoreCase) == true;

    private static readonly string[] MaleNames = ["samec", "jelen", "daněk", "srnec", "muflon", "kamzík", "kozel", "kohout", "krocan"];
    private static readonly string[] FemaleNames = ["samice", "laň", "daněla", "srna", "muflonka", "kamzice", "koza", "slepice", "krůta"];

    public static GameSex SexOf(GameSeason g)
    {
        if (IsYoung(g)) return GameSex.Young;
        if (HasAgeClasses(g)) return GameSex.Male;
        var first = (g.AgeSexCategory ?? "").Split(',')[0].Trim().ToLowerInvariant();
        if (MaleNames.Contains(first)) return GameSex.Male;
        if (FemaleNames.Contains(first)) return GameSex.Female;
        return GameSex.Both;
    }

    private static readonly string[] Roman = ["", "I.", "II.", "III."];

    /// <summary>Název řádku plánu; samci spárkaté zvěře mají u názvu věkovou třídu.</summary>
    public static string LineName(GameSeason g, int ageClass)
    {
        if (ageClass is < 1 or > 3) return g.DisplayName;
        var male = (g.AgeSexCategory ?? "").Split(',')[0].Trim();
        return $"{g.SpeciesName} – {male}, {Roman[ageClass]} věk. třída";
    }
}

/// <summary>Výpočty plánu podle řádků tiskopisů Mysl 1 a 2 (§ 36 odst. 2 zákona č. 449/2001 Sb.).</summary>
public static class PlanMath
{
    /// <summary>
    /// Dopočítá řádky H až N: přírůstek mláďat (samice × KOP), letní stav před lovem (upravený stav + přírůstek),
    /// návrh plánu lovu (letní stav − cílový stav) a předpokládaný stav k 31. 3. příštího roku (letní stav − odsouhlasený plán + vypouštění).
    /// Upravený stav se při prázdné hodnotě převezme ze sčítaného. Tiskopis Mysl 3 se nepočítá.
    /// </summary>
    public static void Recalculate(IReadOnlyList<HuntPlanLine> lines, int form, IReadOnlyDictionary<Guid, GameSeason> games)
    {
        if (form == 3) return;
        foreach (var l in lines) l.Adjusted ??= l.Counted;

        if (form == 1)
        {
            foreach (var species in lines.Where(l => games.ContainsKey(l.GameId)).GroupBy(l => games[l.GameId].SpeciesName))
            {
                var females = species.Where(l => PlanForms.SexOf(games[l.GameId]) == GameSex.Female).ToList();
                var increase = females.Sum(f => (f.Adjusted ?? 0) * (f.Kop ?? 0));
                foreach (var l in species)
                {
                    var young = PlanForms.SexOf(games[l.GameId]) == GameSex.Young;
                    if (young) l.Increase = (int)Math.Round(increase, MidpointRounding.AwayFromZero);
                    l.SummerBefore = (l.Adjusted ?? 0) + (young ? l.Increase ?? 0 : 0);
                }
            }
        }

        foreach (var l in lines)
        {
            if (l.SummerBefore is not { } summer) continue;
            if (l.Target is { } target) l.Proposed = Math.Max(0, summer - target);
            l.NextPredicted = summer - (l.Approved ?? 0) + (l.Release ?? 0);
        }
    }

    /// <summary>Podíl lovu samců jednotlivých věkových tříd v procentech (podle odsouhlaseného plánu, jinak návrhu).</summary>
    public static IReadOnlyList<(int AgeClass, int Count, double Percent)> ClassSplit(IEnumerable<HuntPlanLine> maleLines)
    {
        var rows = maleLines.Where(l => l.AgeClass is >= 1 and <= 3).OrderBy(l => l.AgeClass)
            .Select(l => (l.AgeClass, Count: l.Approved ?? l.Proposed ?? 0)).ToList();
        var total = rows.Sum(r => r.Count);
        return rows.Select(r => (r.AgeClass, r.Count, total == 0 ? 0d : 100d * r.Count / total)).ToList();
    }
}
