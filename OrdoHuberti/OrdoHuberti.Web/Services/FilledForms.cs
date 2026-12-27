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
        app.MapGet("/tiskopisy/vyplneny/8", async (int? rok, int? mesic, HttpContext ctx, ITenantContext tenant, FilledFormService forms) =>
        {
            if (ctx.User.GetTenantId() != tenant.Current.Id) return Results.Forbid();
            var form = await forms.Mysl8Async(rok, mesic);
            return form.Pdf is null ? Results.NotFound() : Results.File(form.Pdf, "application/pdf", form.FileName);
        }).RequireAuthorization(Policies.Manage);

        // Mysl 1 až 7: titulní strana a u Mysl 1 až 3 tabulky z plánu hospodářského roku.
        app.MapGet("/tiskopisy/vyplneny/{no:int:range(1,7)}", async (int no, int? rok, HttpContext ctx, ITenantContext tenant, FilledFormService forms) =>
        {
            if (ctx.User.GetTenantId() != tenant.Current.Id) return Results.Forbid();
            var form = await forms.PlanFormAsync(no, rok);
            if (form.Pdf is not null) return Results.File(form.Pdf, "application/pdf", form.FileName);
            return form.Error is null ? Results.NotFound() : Results.Text(form.Error, "text/plain; charset=utf-8", statusCode: 404);
        }).RequireAuthorization(Policies.Manage);
    }

    /// <summary>Vyplněný tiskopis jako PDF; při chybě je Pdf prázdné a Error případně obsahuje důvod.</summary>
    public sealed record FilledForm(byte[]? Pdf, string FileName, string? Error);

    /// <summary>Generuje vyplněné tiskopisy pro stránky, endpointy i přílohy datových zpráv.</summary>
    public sealed class FilledFormService(IWebHostEnvironment env, IHarvestService harvest, IGameCatalogService catalog,
        ICrudService<PlanParameter> parameters, ICrudService<HuntPlan> plans, ICrudService<HuntPlanLine> planLines, IGroundService grounds)
    {
        public async Task<FilledForm> Mysl8Async(int? rok, int? mesic)
        {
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
            var name = $"Mysl-8-{monthYear}-{month:00}-vyplneno.pdf";
            if (!File.Exists(path)) return new FilledForm(null, name, null);

            using var pdf = new PdfFormFiller(path);
            FillMysl8(pdf, await grounds.GetGroundAsync(), await catalog.GetAsync(), records, monthStart, monthYear, month);
            return new FilledForm(pdf.Save(), name, null);
        }

        public async Task<FilledForm> PlanFormAsync(int no, int? rok)
        {
            var calendar = new PlanCalendar(await parameters.GetAllAsync());
            var year = rok is >= 1990 and <= 2100 ? rok.Value : calendar.SuggestedPlanYear(DateOnly.FromDateTime(DateTime.Today));
            var name = $"Mysl-{no}-{year}-vyplneno.pdf";
            var plan = (await plans.GetAllAsync()).FirstOrDefault(p => p.YearFrom == year);
            if (plan is null && no <= 3)
                return new FilledForm(null, name, $"Pro hospodářský rok {year}/{year + 1} není v aplikaci založen plán (Zvěř → Plány).");

            var path = Path.Combine(env.WebRootPath, "tiskopisy", PlanForms.Get(no).File);
            if (!File.Exists(path)) return new FilledForm(null, name, null);

            var lines = plan is null ? [] : (await planLines.GetAllAsync()).Where(l => l.PlanId == plan.Id).ToList();
            using var pdf = new PdfFormFiller(path);
            FilledPlanForms.Fill(no, pdf, await grounds.GetGroundAsync(), plan, year, await catalog.GetAsync(), lines);
            return new FilledForm(pdf.Save(), name, null);
        }
    }

    private sealed class Tally
    {
        public int Male, Female, Young, Total;
        public readonly int[] ByClass = new int[4];
        // Původ drobné zvěře: [samec/samice, divoká/voliéra].
        public readonly int[,] ByOrigin = new int[2, 2];

        public void Add(GameSex sex, HarvestRecord r)
        {
            Total++;
            switch (sex)
            {
                case GameSex.Female: Female++; break;
                case GameSex.Young: Young++; break;
                default: Male++; break;
            }
            if (sex == GameSex.Male && r.AgeClass is >= 1 and <= 3) ByClass[r.AgeClass.Value]++;
            if (r.Origin is { } o && sex is GameSex.Male or GameSex.Female)
                ByOrigin[sex == GameSex.Male ? 0 : 1, o == GameOrigin.Wild ? 0 : 1]++;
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
    private static readonly double[] Page1ClassCols = [122, 162, 202];
    // Pořadí: samec divoká, samec voliéra, samice divoká, samice voliéra.
    private static readonly double[] Page2OriginMonthCols = [112, 156, 199, 241];
    private static readonly double[] Page2OriginCumCols = [330, 371, 412, 454];
    private static readonly string[] Page2WithOrigin = ["bazant obecny", "bazant kralovsky", "kachna divoka", "krocan divoky"];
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
            e.Cum.Add(sex, r);
            if (r.Date >= monthStart) e.Month.Add(sex, r);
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

        for (var i = 0; i < Page2Species.Length; i++)
        {
            if (!byKey.TryGetValue(Page2Species[i], out var e)) continue;
            var y = Page2Row(i);
            pdf.SetAt(1, Page2MonthTotalX, y, e.Month.Total.ToString(CultureInfo.InvariantCulture));
            pdf.SetAt(1, Page2CumTotalX, y, e.Cum.Total.ToString(CultureInfo.InvariantCulture));

            // Sloupce podle původu mají jen bažanti, kachna a krocan; vyplní se jen u úlovků s uvedeným původem.
            if (!Page2WithOrigin.Contains(Page2Species[i])) continue;
            for (var c = 0; c < 4; c++)
            {
                var monthCount = e.Month.ByOrigin[c / 2, c % 2];
                var cumCount = e.Cum.ByOrigin[c / 2, c % 2];
                if (cumCount == 0) continue;
                pdf.SetAt(1, Page2OriginMonthCols[c], y, monthCount.ToString(CultureInfo.InvariantCulture));
                pdf.SetAt(1, Page2OriginCumCols[c], y, cumCount.ToString(CultureInfo.InvariantCulture));
            }
        }
    }

    private static void Row1(PdfFormFiller pdf, double y, Entry e)
    {
        // Věkové třídy samců (sloupce I.–III.) jen v měsíčním dílu; úlovky bez uvedené třídy se do nich nezapočítají.
        for (var c = 1; c <= 3; c++)
            if (e.Cum.ByClass[c] > 0) pdf.SetAt(0, Page1ClassCols[c - 1], y, e.Month.ByClass[c].ToString(CultureInfo.InvariantCulture));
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
