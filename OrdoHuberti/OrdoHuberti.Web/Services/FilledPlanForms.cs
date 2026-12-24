using System.Globalization;
using System.Text;
using OrdoHuberti.Shared.Models;
using OrdoHuberti.Shared.Services;

namespace OrdoHuberti.Web.Services;

/// <summary>
/// Vyplnění tiskopisů Mysl 1 až 7 z plánu hospodaření. Tabulky Mysl 1 až 3 se plní z řádků plánu (HuntPlanLine),
/// Mysl 4 až 7 mají vyplněnou jen titulní stranu. Pole tabulek mají strojové názvy, proto se hledají podle polohy.
/// </summary>
internal static class FilledPlanForms
{
    private sealed record Item(HuntPlanLine Line, GameSeason Game, GameSex Sex);

    private static readonly Func<HuntPlanLine, int?>[] Getters =
    [
        l => l.Min, l => l.Norm, l => l.Target, l => l.Predicted, l => l.Counted, l => l.Adjusted, l => l.Increase,
        l => l.SummerBefore, l => l.Proposed, l => l.Approved, l => l.Catch, l => l.Release, l => l.NextPredicted,
    ];

    // Mysl 1, strany 2 a 3 (otočené o 90°): sloupce B–N a řádky po sedmi (I., II., III. třída, samci celkem, samice, mláďata, celkem).
    private static readonly double[] M1Cols = [226.5, 251.5, 276.6, 301.7, 326.8, 351.9, 377.5, 403.2, 428.4, 453.4, 478.6, 503.6, 528.9];

    private static readonly double[][] M1Rows =
    [
        [209.6, 239.3, 268.5, 299.1, 329.0, 359.8, 389.9, 419.5, 449.8, 479.6, 510.3, 540.1, 570.3, 600.5, 630.8, 660.5, 690.4, 721.1, 750.9, 781.0, 811.2],
        [208.2, 237.9, 267.1, 297.7, 327.6, 358.4, 388.5, 418.1, 448.4, 478.2, 508.9, 538.7, 568.9, 599.1, 629.4, 659.1, 689.0, 719.7, 749.5, 779.6, 809.9],
    ];

    private static readonly double[][] M1KopTops = [[384.7, 597.4, 808.2], [385.6, 598.4, 809.1]];
    private const double M1KopLeft = 191;
    private const double M1NameLeft = 51.8;
    private const double M1FreeNameTop = 596.2;

    // Druhy s vlastním blokem: [strana tiskopisu (index), blok].
    private static readonly Dictionary<string, (int Page, int Block)> M1Blocks = new()
    {
        ["jelen evropsky"] = (1, 0),
        ["danek skvrnity"] = (1, 1),
        ["muflon"] = (1, 2),
        ["srnec obecny"] = (2, 0),
        ["prase divoke"] = (2, 2),
    };

    // Mysl 2: sloupce 1–8 (zajíc, bažant kohout/slepice/celkem, kachna, krocan, krůta, krocan celkem) a řádky B–G, I–O (řádek H se v plánu nevede).
    private static readonly double[] M2Cols = [206, 251, 295, 339, 384, 428, 472, 517];
    private static readonly double[] M2Rows = [702, 677, 652, 627, 601, 576, 526, 501, 476, 451, 426, 400, 375];

    // Mysl 3: 11 řádků tabulky, název a pět hodnot.
    private static readonly double[] M3Rows = [779.1, 754.2, 728.9, 704.0, 678.7, 653.9, 628.6, 603.2, 577.9, 552.6, 527.8];
    private const double M3NameLeft = 37;
    private static readonly double[] M3Cols = [124.2, 211.9, 299.6, 387.3, 474.1];
    private static readonly Func<HuntPlanLine, int?>[] M3Getters = [l => l.LastYearHunt, l => l.ReportedLast, l => l.Counted, l => l.Proposed, l => l.Approved];

    public static void Fill(int no, PdfFormFiller pdf, HuntingGround? ground, HuntPlan? plan, int year, GameLookup lookup, List<HuntPlanLine> planLines)
    {
        FillCover(no, pdf, ground, plan, year);
        if (no is < 1 or > 3) return;

        var games = lookup.AllRows.ToDictionary(g => g.Id);
        var items = planLines
            .Where(l => !l.IsDeleted && games.ContainsKey(l.GameId))
            .Select(l => new Item(l, games[l.GameId], PlanForms.SexOf(games[l.GameId])))
            .Where(i => PlanForms.FormForRelease(i.Game) == no)
            .ToList();

        switch (no)
        {
            case 1: FillMysl1(pdf, items); break;
            case 2: FillMysl2(pdf, items); break;
            default: FillMysl3(pdf, items); break;
        }
    }

    private static void FillCover(int no, PdfFormFiller pdf, HuntingGround? ground, HuntPlan? plan, int year)
    {
        if (ground is not null)
        {
            pdf.SetByName("honitba_nazev", ground.Name);
            pdf.SetByName(no == 7 ? "evidencni cislo" : "honitba", ground.UhulCode ?? ground.Code);
            pdf.SetByName("drzitel_honitby", Party(ground.HolderName, ground.HolderAddress));
            pdf.SetByName("uzivatel_honitby", Party(ground.UserName, ground.UserAddress));
        }
        // Pole za předtištěným "20" má dvě číslice.
        pdf.SetByName("rok", (year % 100).ToString("00", CultureInfo.InvariantCulture));

        if (plan is null || no == 7) return;
        if (plan.Attachments > 0) pdf.SetByName("prilohy", plan.Attachments.ToString(CultureInfo.InvariantCulture));
        pdf.SetByName("date2", Date(plan.HolderSentOn));
        pdf.SetByName("date4", Date(plan.SubmittedOn));
        pdf.SetByName("komentar", plan.Note);
    }

    private static void FillMysl1(PdfFormFiller pdf, List<Item> items)
    {
        var free = new List<(string Name, List<Item> Items)>();
        foreach (var g in items.GroupBy(i => Key(i.Game.SpeciesName)).OrderBy(g => g.First().Game.SpeciesName, StringComparer.CurrentCultureIgnoreCase))
        {
            if (M1Blocks.TryGetValue(g.Key, out var b)) FillBlock1(pdf, b.Page, b.Block, g.ToList());
            else free.Add((g.First().Game.SpeciesName, g.ToList()));
        }

        // V tiskopisu je jen jeden volný blok; další druhy (sika, jelenec, kamzík) se do něj nevejdou a doplní se ručně.
        if (free.Count > 0)
        {
            pdf.SetAt(2, M1NameLeft, M1FreeNameTop, free[0].Name);
            FillBlock1(pdf, 2, 1, free[0].Items);
        }
    }

    private static void FillBlock1(PdfFormFiller pdf, int page, int block, List<Item> items)
    {
        var rows = M1Rows[page - 1];
        var first = block * 7;
        var males = items.Where(i => i.Sex == GameSex.Male).ToList();

        for (var cls = 1; cls <= 3; cls++)
            WriteRow1(pdf, page, rows[first + cls - 1], males.Where(i => i.Line.AgeClass == cls));
        WriteRow1(pdf, page, rows[first + 3], males);
        WriteRow1(pdf, page, rows[first + 4], items.Where(i => i.Sex == GameSex.Female));
        WriteRow1(pdf, page, rows[first + 5], items.Where(i => i.Sex == GameSex.Young));
        WriteRow1(pdf, page, rows[first + 6], items);

        // KOP se přebírá z řádku samic, jinak z prvního řádku, který ho má vyplněný.
        var kop = items.OrderBy(i => i.Sex == GameSex.Female ? 0 : 1).Select(i => i.Line.Kop).FirstOrDefault(k => k is not null);
        if (kop is { } k) pdf.SetAt(page, M1KopLeft, M1KopTops[page - 1][block], k.ToString("0.##", OrdoTheme.Czech));
    }

    private static void WriteRow1(PdfFormFiller pdf, int page, double top, IEnumerable<Item> items)
    {
        var lines = items.Select(i => i.Line).ToList();
        for (var c = 0; c < Getters.Length; c++)
            pdf.SetAt(page, M1Cols[c], top, Text(Sum(lines, Getters[c])));
    }

    private static void FillMysl2(PdfFormFiller pdf, List<Item> items)
    {
        List<Item> Of(string key) => items.Where(i => Key(i.Game.SpeciesName) == key).ToList();

        WriteCol2(pdf, 0, Of("zajic polni"));

        // Formulář má jediný sloupec bažanta ("nehodící se škrtněte"): použije se bažant obecný, jinak královský.
        var pheasant = Of("bazant obecny");
        if (pheasant.Count == 0) pheasant = Of("bazant kralovsky");
        WriteCol2(pdf, 1, pheasant.Where(i => i.Sex == GameSex.Male).ToList());
        WriteCol2(pdf, 2, pheasant.Where(i => i.Sex == GameSex.Female).ToList());
        WriteCol2(pdf, 3, pheasant);

        WriteCol2(pdf, 4, Of("kachna divoka"));

        var turkey = Of("krocan divoky");
        WriteCol2(pdf, 5, turkey.Where(i => i.Sex == GameSex.Male).ToList());
        WriteCol2(pdf, 6, turkey.Where(i => i.Sex == GameSex.Female).ToList());
        WriteCol2(pdf, 7, turkey);
    }

    private static void WriteCol2(PdfFormFiller pdf, int col, List<Item> items)
    {
        var lines = items.Select(i => i.Line).ToList();
        for (var r = 0; r < Getters.Length; r++)
            pdf.SetAt(1, M2Cols[col], M2Rows[r], Text(Sum(lines, Getters[r])));
    }

    private static void FillMysl3(PdfFormFiller pdf, List<Item> items)
    {
        // Tabulka má 11 řádků; další řádky plánu se do tiskopisu nevejdou a doplní se na přílohu.
        var ordered = items
            .OrderBy(i => GameGroups.Order(i.Game.Category))
            .ThenBy(i => i.Game.SpeciesName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(i => i.Sex == GameSex.Male ? 0 : i.Sex == GameSex.Female ? 1 : i.Sex == GameSex.Young ? 2 : 3)
            .ThenBy(i => i.Game.AgeSexCategory)
            .Take(M3Rows.Length);

        var row = 0;
        foreach (var i in ordered)
        {
            pdf.SetAt(1, M3NameLeft, M3Rows[row], i.Game.DisplayName);
            for (var c = 0; c < M3Cols.Length; c++)
                pdf.SetAt(1, M3Cols[c], M3Rows[row], Text(M3Getters[c](i.Line)));
            row++;
        }
    }

    private static int? Sum(List<HuntPlanLine> lines, Func<HuntPlanLine, int?> get)
    {
        var values = lines.Select(get).Where(v => v.HasValue).ToList();
        return values.Count == 0 ? null : values.Sum(v => v!.Value);
    }

    private static string? Text(int? value) => value?.ToString(CultureInfo.InvariantCulture);

    private static string? Date(DateOnly? d) => d?.ToString("d. M. yyyy", OrdoTheme.Czech);

    private static string? Party(string? name, string? address) =>
        string.IsNullOrWhiteSpace(address) ? name : string.IsNullOrWhiteSpace(name) ? address : $"{name}, {address}";

    private static string Key(string name)
    {
        var d = name.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        return new string(d.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());
    }
}
