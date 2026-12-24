using System.Globalization;
using System.Text;
using OrdoHuberti.Shared.Models;
using OrdoHuberti.Shared.Services;

namespace OrdoHuberti.Web.Services;

/// <summary>Vyplněné tiskopisy Mysl z dat aplikace. Jde o pracovní podklad: hlášení se nikam neodesílá, podepisuje a podává uživatel honitby.</summary>
public static class FilledForms
{
    public static void MapFilledForms(this IEndpointRouteBuilder app)
    {
        app.MapGet("/tiskopisy/vyplneny/8", async (int? rok, int? mesic, HttpContext ctx, ITenantContext tenant, IWebHostEnvironment env,
            IHarvestService harvest, IGameCatalogService catalog, ICrudService<PlanParameter> parameters, IGroundService grounds) =>
        {
            if (ctx.User.GetTenantId() != tenant.Current.Id) return Results.Forbid();

            var calendar = new PlanCalendar(await parameters.GetAllAsync());
            var today = DateOnly.FromDateTime(DateTime.Today);
            var start = calendar.HuntYearStart(today.Year);
            var year = rok is >= 1990 and <= 2100 ? rok.Value : start is { } s && today < s ? today.Year - 1 : today.Year;
            var month = mesic is >= 1 and <= 12 ? mesic.Value : today.Month;

            var first = calendar.HuntYearStart(year)?.Month ?? 1;
            var monthYear = month >= first ? year : year + 1;
            var yearStart = calendar.HuntYearStart(year) ?? new DateOnly(year, 1, 1);
            var monthStart = new DateOnly(monthYear, month, 1);
            var monthEnd = monthStart.AddMonths(1).AddDays(-1);

            var records = (await harvest.GetRecordsAsync(year)).Concat(await harvest.GetRecordsAsync(year + 1))
                .GroupBy(r => r.Id).Select(g => g.First())
                .Where(r => r.Date >= yearStart && r.Date <= monthEnd).ToList();

            var path = Path.Combine(env.WebRootPath, "tiskopisy", PlanForms.Get(8).File);
            if (!File.Exists(path)) return Results.NotFound();

            using var pdf = new PdfFormFiller(path);
            FillMysl8(pdf, await grounds.GetGroundAsync(), await catalog.GetAsync(), records, monthStart, monthYear, month);
            return Results.File(pdf.Save(), "application/pdf", $"Mysl-8-{monthYear}-{month:00}-vyplneno.pdf");
        }).RequireAuthorization(Policies.Manage);
    }

    private sealed class Tally
    {
        public int Male, Female, Young, Total;

        public void Add(GameSex sex)
        {
            Total++;
            switch (sex)
            {
                case GameSex.Female: Female++; break;
                case GameSex.Young: Young++; break;
                default: Male++; break;
            }
        }
    }

    private sealed class Entry(string name)
    {
        public string Name { get; } = name;
        public readonly Tally Month = new();
        public readonly Tally Cum = new();
    }

    // Druhy v řádcích tiskopisu Mysl 8 (název bez diakritiky a malými písmeny).
    private static readonly string[] Page1Species =
        ["jelen evropsky", "danek skvrnity", "srnec obecny", "muflon", "prase divoke", "jelenec beloocasy", "kamzik horsky", "sika japonsky", "sika dybowskeho"];

    private static readonly string[] Page2Species =
        ["zajic polni", "kralik divoky", "bazant obecny", "bazant kralovsky", "kachna divoka", "polak velky", "polak chocholacka", "lyska cerna",
         "husa velka", "husa polni", "husa belocela", "holub hrivnac", "krocan divoky"];

    // Polohy polí: horní hrana řádku a levý okraj sloupce (body PDF).
    private static readonly double[] Page1Rows = [319, 297, 275, 253, 231, 209, 187, 165, 143];
    private static readonly double[] Page1FreeRows = [121, 98, 76];
    private static readonly double[] Page1MonthCols = [242, 281, 321, 361];
    private static readonly double[] Page1CumCols = [401, 441, 481, 521];
    private const double Page2MonthTotalX = 284;
    private const double Page2CumTotalX = 496;

    private static double Page2Row(int index) => 744 - 22 * index;

    private static void FillMysl8(PdfFormFiller pdf, HuntingGround? ground, GameLookup lookup, List<HarvestRecord> records,
        DateOnly monthStart, int monthYear, int month)
    {
        if (ground is not null)
        {
            pdf.SetByName("honitba_nazev", ground.Name);
            pdf.SetByName("honitba", ground.UhulCode ?? ground.Code);
            pdf.SetByName("drzitel_honitby", Party(ground.HolderName, ground.HolderAddress));
            pdf.SetByName("uzivatel_honitby", Party(ground.UserName, ground.UserAddress));
        }
        pdf.SetByName("rok.1", new DateTime(2000, month, 1).ToString("MMMM", OrdoTheme.Czech));
        pdf.SetByName("rok.0", (monthYear % 100).ToString("00", CultureInfo.InvariantCulture));

        var byKey = new Dictionary<string, Entry>();
        var otherSparkata = new Dictionary<string, Entry>();
        var all = lookup.AllRows.ToDictionary(x => x.Id);
        foreach (var r in records)
        {
            if (!all.TryGetValue(r.GameId, out var g)) continue;
            var key = Key(g.SpeciesName);
            var target = Page1Species.Contains(key) || Page2Species.Contains(key) ? byKey
                : g.Category == GameGroups.Sparkata ? otherSparkata : null;
            if (target is null) continue;
            if (!target.TryGetValue(key, out var e)) target[key] = e = new Entry(g.SpeciesName);
            var sex = PlanForms.SexOf(g);
            e.Cum.Add(sex);
            if (r.Date >= monthStart) e.Month.Add(sex);
        }

        for (var i = 0; i < Page1Species.Length; i++)
            if (byKey.TryGetValue(Page1Species[i], out var e)) Row1(pdf, Page1Rows[i], e);

        var free = 0;
        foreach (var e in otherSparkata.Values.OrderBy(v => v.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            if (free >= Page1FreeRows.Length) break;
            pdf.SetAt(0, 37, Page1FreeRows[free], e.Name);
            Row1(pdf, Page1FreeRows[free], e);
            free++;
        }

        // Původ drobné zvěře (z divoké populace / z voliérového chovu) se neeviduje, vyplní se jen sloupce celkem.
        for (var i = 0; i < Page2Species.Length; i++)
        {
            if (!byKey.TryGetValue(Page2Species[i], out var e)) continue;
            var y = Page2Row(i);
            pdf.SetAt(1, Page2MonthTotalX, y, e.Month.Total.ToString(CultureInfo.InvariantCulture));
            pdf.SetAt(1, Page2CumTotalX, y, e.Cum.Total.ToString(CultureInfo.InvariantCulture));
        }
    }

    private static void Row1(PdfFormFiller pdf, double y, Entry e)
    {
        // Věkové třídy samců (sloupce I.–III.) zůstávají prázdné, úlovek se zatím eviduje jen jako samec/samice/mládě.
        int[] month = [e.Month.Male, e.Month.Female, e.Month.Young, e.Month.Total];
        int[] cum = [e.Cum.Male, e.Cum.Female, e.Cum.Young, e.Cum.Total];
        for (var c = 0; c < month.Length; c++) pdf.SetAt(0, Page1MonthCols[c], y, month[c].ToString(CultureInfo.InvariantCulture));
        for (var c = 0; c < cum.Length; c++) pdf.SetAt(0, Page1CumCols[c], y, cum[c].ToString(CultureInfo.InvariantCulture));
    }

    private static string? Party(string? name, string? address) =>
        string.IsNullOrWhiteSpace(address) ? name : string.IsNullOrWhiteSpace(name) ? address : $"{name}, {address}";

    private static string Key(string name)
    {
        var d = name.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        return new string(d.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());
    }
}
