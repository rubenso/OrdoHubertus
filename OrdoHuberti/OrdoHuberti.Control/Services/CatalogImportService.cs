using System.Globalization;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using OrdoHuberti.Control.Data;

namespace OrdoHuberti.Control.Services;

public sealed record CatalogProgress(string Phase, int Done, int Total, string? Message = null);

public sealed record CatalogImportResult(
    int NumberMatched, int RowsRead, int UniqueCodes, int DuplicateRows, int ConflictingCodes, int Missing, int Created, int Updated,
    int Skipped, int PointOutside, IReadOnlyList<string> Passes, string? Warning)
{
    public bool Complete => Missing == 0;
}

/// <summary>
/// Fáze 1: import honiteb z NLI/ÚHÚL WFS (geometrie, výměra, držitel/uživatel). Stažené stránky se ukládají do
/// App_Data\import\uhul-honitby, takže import lze opakovat bez stahování. Řádky se přepisují podle kódu honitby.
/// </summary>
public sealed class CatalogImportService(IDbContextFactory<ControlDbContext> factory, IHttpClientFactory httpFactory, ControlPaths paths)
{
    public const string WfsUrl = "https://gp.nli.gov.cz/wfs_uhul/service.svc/get";
    public const int PageSize = 500;
    private const string Layer = "gmgml:mysl_honi";
    private const double SimplifyToleranceMeters = 4;

    public string ImportDirectory => Path.Combine(paths.Root, "import", "uhul-honitby");

    /// <summary>Kód ve tvaru používaném v aplikaci (bez předpony CZ).</summary>
    public static string ToUhulCode(string code) => code.StartsWith("CZ", StringComparison.OrdinalIgnoreCase) ? code[2..] : code;

    /// <summary>Způsoby řazení stránek v pořadí, v jakém se zkoušejí. Dvouklíčové je unikátní, ale na serveru NLI může být pomalé.</summary>
    // Unique = řazení je jednoznačné vzhledem k obsahu záznamů (shody klíčů jsou jen mezi identickými záznamy), takže stránkování nic neztratí.
    private sealed record SortPass(string Tag, string SortBy, bool Probe = false, bool Unique = false);

    private static readonly SortPass[] Passes =
    [
        new("NAZEVHONITBY+HONITBA", "NAZEVHONITBY,HONITBA", Probe: true, Unique: true),
        new("NAZEVHONITBY-asc", "NAZEVHONITBY"),
        new("NAZEVHONITBY-desc", "NAZEVHONITBY%20DESC"),
        new("VYMERA_SA-asc", "VYMERA_SA"),
        new("VYMERA_SA-desc", "VYMERA_SA%20DESC"),
    ];

    private sealed class PassUnavailableException(string message) : Exception(message);

    private sealed class RunState
    {
        public HashSet<string> Seen = [];
        public int Rows, DuplicateRows, Conflicts, Created, Updated, Skipped, Outside;
    }

    public async Task<CatalogImportResult> ImportAsync(bool forceDownload, IProgress<CatalogProgress>? progress, CancellationToken ct)
    {
        Directory.CreateDirectory(ImportDirectory);
        var http = httpFactory.CreateClient("catalog");

        progress?.Report(new("Zjišťuji počet honiteb", 0, 0));
        var total = await GetNumberMatchedAsync(http, ct);
        var sourceDate = DateTime.UtcNow;
        var state = new RunState();
        var report = new List<string>();

        // Řazení podle neunikátního klíče může na hranici stránek záznam přeskočit. Dvouklíčové řazení (název, kód) je v praxi
        // jednoznačné: shody klíčů nastávají jen mezi identickými záznamy (zdroj obsahuje duplicitní řádky „nehonební“), takže
        // případné přeskočení nic neztratí. Při nutnosti jednoklíčového řazení se kódy doplňují dalšími průchody s jiným řazením
        // (sloučení podle UhulCode), dokud počet unikátních kódů roste.
        var stalled = 0; var firstPassRows = -1; var uniqueSortUsed = false;
        foreach (var pass in Passes)
        {
            if (uniqueSortUsed || stalled >= 1 && report.Count >= 2) break;
            var before = state.Seen.Count;
            try
            {
                var rows = await RunPassAsync(http, pass, total, forceDownload, state, sourceDate, progress, ct);
                if (firstPassRows < 0) firstPassRows = rows;
                if (pass.Unique) uniqueSortUsed = true;
                report.Add($"{pass.Tag}: přečteno {rows} záznamů, nových kódů {state.Seen.Count - before}, celkem {state.Seen.Count}");
            }
            catch (PassUnavailableException ex) { report.Add($"{pass.Tag}: přeskočeno ({ex.Message})"); continue; }
            stalled = state.Seen.Count == before ? stalled + 1 : 0;
        }

        // Chybějící = záznamy, které server v prvním průchodu nedodal (celkem přečtených záznamů < numberMatched).
        var missing = Math.Max(0, total - Math.Max(firstPassRows, 0));
        string? warning = null;
        if (missing > 0) warning = $"Server dodal jen {firstPassRows} z {total} záznamů, chybí {missing}. Kódy chybějících nelze zjistit. Zkuste import znovu.";
        else if (!uniqueSortUsed) warning = "Dvouklíčové řazení nebylo dostupné; úplnost je ověřena jen sloučením průchodů s jiným řazením, proto je vhodné import později zopakovat.";
        if (state.Conflicts > 0) warning = (warning is null ? "" : warning + " ") + $"{state.Conflicts} kódů má ve zdroji více různých záznamů, uložen je první.";
        await using (var db = await factory.CreateDbContextAsync(ct))
        {
            var inDb = await db.Catalog.CountAsync(ct);
            if (inDb != state.Seen.Count) warning = (warning is null ? "" : warning + " ") + $"V katalogu je {inDb} honiteb, v tomto běhu jich bylo staženo {state.Seen.Count} (zbytek pochází z dřívějších importů).";
            progress?.Report(new("Zmenšuji databázi (VACUUM)", state.Seen.Count, total));
            try { await db.Database.ExecuteSqlRawAsync("VACUUM", ct); } catch (Exception ex) { warning = (warning is null ? "" : warning + " ") + "VACUUM selhal: " + ex.Message; }
        }
        progress?.Report(new("Import dokončen", state.Seen.Count, total));
        return new CatalogImportResult(total, Math.Max(firstPassRows, 0), state.Seen.Count, state.DuplicateRows, state.Conflicts, missing, state.Created, state.Updated, state.Skipped, state.Outside, report, warning);
    }

    private async Task<int> RunPassAsync(HttpClient http, SortPass pass, int total, bool force, RunState st, DateTime sourceDate, IProgress<CatalogProgress>? progress, CancellationToken ct)
    {
        var pages = (total + PageSize - 1) / PageSize;
        var passHash = new Dictionary<string, string>();
        var rows = 0;
        for (var page = 0; page < pages; page++)
        {
            ct.ThrowIfCancellationRequested();
            var start = page * PageSize;
            progress?.Report(new($"Stahuji honitby ({pass.Tag})", st.Seen.Count, total, $"Stránka {page + 1}/{pages}"));
            // Cache je rozlišená způsobem řazení, aby se nemíchaly stránky z různých řazení.
            var file = Path.Combine(ImportDirectory, $"page-{pass.Tag}-{start}.geojson");
            var bytes = await LoadPageAsync(http, pass, file, start, Math.Min(PageSize, total - start), force, ct);

            using var doc = JsonDocument.Parse(bytes);
            var parsed = new List<ParsedFeature>();
            foreach (var f in doc.RootElement.GetProperty("features").EnumerateArray())
            {
                rows++;
                var code = f.TryGetProperty("properties", out var props) && Str(props, "HONITBA") is { Length: > 0 } c ? ToUhulCode(c.Trim()) : null;
                if (code is null) { st.Skipped++; continue; }
                var hash = Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.UTF8.GetBytes(f.GetRawText())));
                if (passHash.TryGetValue(code, out var firstHash))
                {
                    // Stejný kód podruhé: identický záznam = duplicitní řádek ve zdroji, jiný obsah = konflikt (uložen je první).
                    if (firstHash == hash) st.DuplicateRows++; else st.Conflicts++;
                    continue;
                }
                passHash[code] = hash;
                if (st.Seen.Contains(code)) continue;                      // už načteno v předchozím průchodu
                var p = Parse(f);
                if (p is null) { st.Skipped++; continue; }
                parsed.Add(p);
            }
            await UpsertAsync(parsed, st, sourceDate, ct);
        }
        return rows;
    }

    private async Task UpsertAsync(List<ParsedFeature> parsed, RunState st, DateTime sourceDate, CancellationToken ct)
    {
        if (parsed.Count == 0) return;
        await using var db = await factory.CreateDbContextAsync(ct);
        var codes = parsed.Select(x => x.Code).ToList();
        var existing = await db.Catalog.Where(e => codes.Contains(e.UhulCode)).ToDictionaryAsync(e => e.UhulCode, ct);
        var ids = existing.Values.Select(e => e.Id).ToList();
        var boundaries = await db.CatalogBoundaries.Where(b => ids.Contains(b.EntryId)).ToDictionaryAsync(b => b.EntryId, ct);

        foreach (var p in parsed)
        {
            if (!existing.TryGetValue(p.Code, out var entry))
            {
                entry = new HonitbaCatalogEntry { UhulCode = p.Code };
                db.Catalog.Add(entry);
                existing[p.Code] = entry;
                st.Created++;
            }
            else st.Updated++;

            var movedPoint = entry.AdminStatus == CatalogAdminStatus.Resolved
                && (Math.Abs(entry.Latitude - p.Lat) > 1e-5 || Math.Abs(entry.Longitude - p.Lon) > 1e-5);
            Apply(entry, p, sourceDate);
            // Zařazení se zachová, jen když se vnitřní bod nezměnil; jinak by neodpovídalo poloze.
            if (movedPoint) ResetAdmin(entry);
            if (!p.PointInside) st.Outside++;
            st.Seen.Add(p.Code);

            if (boundaries.TryGetValue(entry.Id, out var b)) b.GeoJson = p.GeoJson;
            else
            {
                var nb = new HonitbaCatalogBoundary { EntryId = entry.Id, GeoJson = p.GeoJson };
                db.CatalogBoundaries.Add(nb);
                boundaries[entry.Id] = nb;
            }
        }
        await db.SaveChangesAsync(ct);
    }

    // ---------- stahování ----------

    private async Task<int> GetNumberMatchedAsync(HttpClient http, CancellationToken ct)
    {
        var url = $"{WfsUrl}?SERVICE=WFS&VERSION=2.0.0&REQUEST=GetFeature&TYPENAMES={Layer}&RESULTTYPE=hits";
        var xml = await WithRetry(() => http.GetStringAsync(url, ct), ct, attempts: 8, baseDelaySeconds: 10);
        var n = XDocument.Parse(xml).Root?.Attribute("numberMatched")?.Value;
        return int.TryParse(n, out var total) && total > 0 ? total : throw new InvalidOperationException("WFS nevrátilo numberMatched.");
    }

    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(90);

    private async Task<byte[]> LoadPageAsync(HttpClient http, SortPass pass, string file, int start, int expected, bool force, CancellationToken ct)
    {
        if (!force && File.Exists(file))
        {
            var cached = await File.ReadAllBytesAsync(file, ct);
            if (IsValidPage(cached, expected)) return cached;
        }
        // Přesně EPSG:4326 (urn:ogc:def:crs:EPSG::4326 vrací 400); neexistující stránku nestahujeme (vrací neplatný JSON).
        var url = $"{WfsUrl}?SERVICE=WFS&VERSION=2.0.0&REQUEST=GetFeature&TYPENAMES={Layer}&COUNT={PageSize}&STARTINDEX={start}" +
                  $"&SRSNAME=EPSG:4326&OUTPUTFORMAT=application/geo%2Bjson&SORTBY={pass.SortBy}";
        byte[] bytes;
        if (pass.Probe && start == 0)
        {
            // Dvouklíčové řazení bývá na serveru pomalé: zkusí se jednou s limitem, jinak se průchod přeskočí.
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(ProbeTimeout);
            try { bytes = await http.GetByteArrayAsync(url, cts.Token); }
            catch (Exception ex) when (!ct.IsCancellationRequested && ex is OperationCanceledException or HttpRequestException)
            { throw new PassUnavailableException($"první stránka nepřišla do {ProbeTimeout.TotalSeconds:0} s"); }
            if (!IsValidPage(bytes, expected)) throw new PassUnavailableException("neplatná odpověď");
        }
        else
        {
            bytes = await WithRetry(async () =>
            {
                var b = await http.GetByteArrayAsync(url, ct);
                if (!IsValidPage(b, expected)) throw new InvalidDataException("WFS vrátilo neplatný nebo neúplný JSON.");
                return b;
            }, ct, attempts: 8, baseDelaySeconds: 10);
        }
        var tmp = file + ".tmp";
        await File.WriteAllBytesAsync(tmp, bytes, ct);
        File.Move(tmp, file, overwrite: true);
        return bytes;
    }

    private static bool IsValidPage(byte[] bytes, int expected)
    {
        try
        {
            using var d = JsonDocument.Parse(bytes);
            return d.RootElement.TryGetProperty("features", out var f) && f.GetArrayLength() == expected;
        }
        catch (JsonException) { return false; }
    }

    /// <summary>Opakuje požadavek s rostoucím odstupem (baseDelaySeconds · n², nejvýš 5 min). Server NLI občas hlásí „queue full“ (HTTP 400).</summary>
    internal static async Task<T> WithRetry<T>(Func<Task<T>> action, CancellationToken ct, int attempts = 4, int baseDelaySeconds = 2)
    {
        for (var i = 1; ; i++)
        {
            try { return await action(); }
            catch (Exception ex) when (i < attempts && !ct.IsCancellationRequested && ex is HttpRequestException or TaskCanceledException or InvalidDataException or IOException)
            { await Task.Delay(TimeSpan.FromSeconds(Math.Min(300, baseDelaySeconds * i * i)), ct); }
        }
    }

    // ---------- mapování ----------

    private sealed record ParsedFeature(
        string Code, string Name, double AreaHa, string? OwnerType, string? UserType, string? HolderRaw, string? UserRaw,
        string? UserIco, string? UserFirst, string? UserLast, double Lat, double Lon, GeoBounds Bounds, int Zoom, string GeoJson, bool PointInside);

    private static ParsedFeature? Parse(JsonElement f)
    {
        if (!f.TryGetProperty("properties", out var p) || !f.TryGetProperty("geometry", out var g)) return null;
        var code = Str(p, "HONITBA");
        if (string.IsNullOrWhiteSpace(code)) return null;
        var polys = GeoUtil.ParseGeometry(g);
        if (polys.Count == 0) return null;

        var bounds = GeoUtil.Bounds(polys);
        var simple = GeoUtil.Simplify(polys, SimplifyToleranceMeters);
        var (lon, lat) = GeoUtil.InteriorPoint(simple);
        if (!GeoUtil.Contains(polys, lon, lat))
        {
            (lon, lat) = GeoUtil.InteriorPoint(polys);
        }
        var inside = GeoUtil.Contains(polys, lon, lat);

        var area = p.TryGetProperty("VYMERA_SA", out var a) && a.ValueKind == JsonValueKind.Number ? a.GetDouble()
            : double.TryParse(Str(p, "VYMERA_SA"), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsedArea) ? parsedArea : 0;
        return new ParsedFeature(
            ToUhulCode(code.Trim()), Str(p, "NAZEVHONITBY") ?? code, area, Str(p, "DRUH_MAJITELE"), Str(p, "DRUH_UZIVATELE"),
            Str(p, "DRZITELHONITBY"), Str(p, "UZIVATELHONITBY"), Str(p, "UZIVATEL_IC"), Str(p, "UZIVATEL_JMENO"), Str(p, "UZIVATEL_PRIJMENI"),
            Math.Round(lat, 6), Math.Round(lon, 6), bounds, GeoUtil.SuggestZoom(bounds), GeoUtil.ToGeoJson(simple), inside);
    }

    private static string? Str(JsonElement p, string name)
        => p.TryGetProperty(name, out var v) ? v.ValueKind switch { JsonValueKind.String => v.GetString(), JsonValueKind.Number => v.GetRawText(), _ => null } : null;

    private static void Apply(HonitbaCatalogEntry e, ParsedFeature p, DateTime sourceDate)
    {
        // E-mail ani telefon uživatele se záměrně neimportují (osobní údaje).
        e.Name = p.Name; e.AreaHa = p.AreaHa; e.OwnerType = p.OwnerType; e.UserType = p.UserType;
        e.HolderRaw = p.HolderRaw; e.UserRaw = p.UserRaw; e.UserIco = p.UserIco; e.UserFirstName = p.UserFirst; e.UserLastName = p.UserLast;
        e.Latitude = p.Lat; e.Longitude = p.Lon;
        e.MinLon = Math.Round(p.Bounds.MinLon, 6); e.MinLat = Math.Round(p.Bounds.MinLat, 6);
        e.MaxLon = Math.Round(p.Bounds.MaxLon, 6); e.MaxLat = Math.Round(p.Bounds.MaxLat, 6);
        e.SuggestedZoom = p.Zoom;
        e.Source = "NLI/ÚHÚL"; e.SourceDate = sourceDate; e.SourceVersion = "WFS 2.0.0 mysl_honi";
    }

    public static void ResetAdmin(HonitbaCatalogEntry e)
    {
        e.RegionCode = e.DistrictCode = e.OrpCode = e.MunicipalityCode = null;
        e.Region = e.District = e.Orp = e.Municipality = null;
        e.AdminStatus = CatalogAdminStatus.Missing; e.AdminSource = null; e.AdminResolvedAt = null;
    }
}
