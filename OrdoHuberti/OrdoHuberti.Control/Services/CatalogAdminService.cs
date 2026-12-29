using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OrdoHuberti.Control.Data;

namespace OrdoHuberti.Control.Services;

public sealed record AdminUnit(int Code, string Name);
public sealed record AdminLookup(AdminUnit? Municipality, AdminUnit? Orp, AdminUnit? District, AdminUnit? Region)
{
    /// <summary>Okres je volitelný: Praha ho v RUIAN nemá (vrstva Okres pro ni nic nevrací).</summary>
    public bool IsComplete => Municipality is not null && Region is not null;
}

public sealed record AdminResolveResult(int Candidates, int Resolved, int Failed, int Empty);

/// <summary>
/// Fáze 2: kraj, okres, ORP a obec z ČÚZK RUIAN podle vnitřního bodu honitby (veřejná ArcGIS REST služba bez klíče).
/// Volá se sekvenčně v rámci jedné honitby a nejvýše ve 3 honitbách současně, s opakováním a cache.
/// </summary>
public sealed class CatalogAdminService(IDbContextFactory<ControlDbContext> factory, IHttpClientFactory httpFactory)
{
    public const string BaseUrl = "https://ags.cuzk.cz/arcgis/rest/services/RUIAN/Prohlizeci_sluzba_nad_daty_RUIAN/MapServer";
    public const string SourceName = "ČÚZK RUIAN";
    private const int MaxParallel = 3;
    private const int BatchSize = 50;

    private readonly ConcurrentDictionary<string, AdminUnit?> _cache = new();

    public async Task<AdminLookup> LookupAsync(double lon, double lat, CancellationToken ct, HttpClient? http = null)
    {
        http ??= httpFactory.CreateClient("catalog");
        var municipality = await QueryLayerAsync(http, 12, lon, lat, ct);
        var orp = await QueryLayerAsync(http, 14, lon, lat, ct);
        var district = await QueryLayerAsync(http, 15, lon, lat, ct);
        var region = await QueryLayerAsync(http, 17, lon, lat, ct);
        return new AdminLookup(municipality, orp, district, region);
    }

    private async Task<AdminUnit?> QueryLayerAsync(HttpClient http, int layer, double lon, double lat, CancellationToken ct)
    {
        string N(double v) => v.ToString("0.######", CultureInfo.InvariantCulture);
        var key = $"{layer}:{N(lon)}:{N(lat)}";
        if (_cache.TryGetValue(key, out var hit)) return hit;

        var url = $"{BaseUrl}/{layer}/query?f=json&geometry={N(lon)},{N(lat)}&geometryType=esriGeometryPoint&inSR=4326" +
                  "&spatialRel=esriSpatialRelIntersects&outFields=kod,nazev&returnGeometry=false";
        var unit = await CatalogImportService.WithRetry(async () =>
        {
            var json = await http.GetStringAsync(url, ct);
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("error", out var err)) throw new InvalidDataException("RUIAN: " + err.GetRawText());
            if (!doc.RootElement.TryGetProperty("features", out var features) || features.GetArrayLength() == 0) return null;
            var attrs = features[0].GetProperty("attributes");
            if (!attrs.TryGetProperty("kod", out var kod) || kod.ValueKind != JsonValueKind.Number) return null;
            var name = attrs.TryGetProperty("nazev", out var n) ? n.GetString() : null;
            return string.IsNullOrWhiteSpace(name) ? null : new AdminUnit(kod.GetInt32(), name);
        }, ct);
        _cache[key] = unit;
        return unit;
    }

    /// <summary>Doplní zařazení honitbám ve stavu „nedoplněno“. Neúspěšné nebo prázdné dotazy import neblokují, zůstanou nedoplněné.</summary>
    public async Task<AdminResolveResult> ResolveMissingAsync(IProgress<CatalogProgress>? progress, CancellationToken ct)
    {
        List<(Guid Id, double Lat, double Lon)> todo;
        await using (var db = await factory.CreateDbContextAsync(ct))
        {
            todo = (await db.Catalog.AsNoTracking().Where(e => e.AdminStatus == CatalogAdminStatus.Missing)
                .OrderBy(e => e.UhulCode).Select(e => new { e.Id, e.Latitude, e.Longitude }).ToListAsync(ct))
                .Select(e => (e.Id, e.Latitude, e.Longitude)).ToList();
        }

        var http = httpFactory.CreateClient("catalog");
        http.Timeout = TimeSpan.FromSeconds(30);
        int done = 0, resolved = 0, failed = 0, empty = 0, consecutiveFailures = 0;
        var pending = new List<(Guid Id, AdminLookup Lookup)>();
        var saveLock = new SemaphoreSlim(1, 1);
        var listLock = new object();

        async Task Flush(bool all)
        {
            List<(Guid Id, AdminLookup Lookup)>? batch = null;
            lock (listLock)
            {
                if (pending.Count >= BatchSize || all && pending.Count > 0) { batch = pending; pending = new(); }
            }
            if (batch is null) return;
            await saveLock.WaitAsync(CancellationToken.None);
            try { await SaveBatchAsync(batch); }
            finally { saveLock.Release(); }
        }

        progress?.Report(new("Doplňuji kraj, okres a obec (ČÚZK RUIAN)", 0, todo.Count));
        try
        {
            await Parallel.ForEachAsync(todo, new ParallelOptions { MaxDegreeOfParallelism = MaxParallel, CancellationToken = ct }, async (item, token) =>
            {
                AdminLookup? lookup = null;
                try { lookup = await LookupAsync(item.Lon, item.Lat, token, http); Interlocked.Exchange(ref consecutiveFailures, 0); }
                catch (Exception ex) when (ex is not OperationCanceledException || !token.IsCancellationRequested)
                {
                    Interlocked.Increment(ref failed);
                    // Při výpadku služby nemá smysl dál zahlcovat dotazy.
                    if (Interlocked.Increment(ref consecutiveFailures) >= 15) throw new InvalidOperationException("RUIAN opakovaně neodpovídá, doplňování bylo zastaveno: " + ex.Message);
                }

                if (lookup is not null)
                {
                    if (lookup.IsComplete) Interlocked.Increment(ref resolved); else Interlocked.Increment(ref empty);
                    lock (listLock) pending.Add((item.Id, lookup));
                    await Flush(false);
                }
                var n = Interlocked.Increment(ref done);
                if (n % 10 == 0 || n == todo.Count) progress?.Report(new("Doplňuji kraj, okres a obec (ČÚZK RUIAN)", n, todo.Count, $"doplněno {resolved}, nedoplněno {empty + failed}"));
            });
        }
        finally { await Flush(true); }

        progress?.Report(new("Doplnění zařazení dokončeno", todo.Count, todo.Count, $"doplněno {resolved}, nedoplněno {empty + failed}"));
        return new AdminResolveResult(todo.Count, resolved, failed, empty);
    }

    private async Task SaveBatchAsync(List<(Guid Id, AdminLookup Lookup)> batch)
    {
        await using var db = await factory.CreateDbContextAsync();
        var ids = batch.Select(b => b.Id).ToList();
        var entries = await db.Catalog.Where(e => ids.Contains(e.Id)).ToDictionaryAsync(e => e.Id);
        foreach (var (id, l) in batch)
        {
            if (!entries.TryGetValue(id, out var e)) continue;
            // Ukládá se jen to, co RUIAN skutečně vrátilo; nic se neodvozuje z kódu honitby.
            e.MunicipalityCode = l.Municipality?.Code; e.Municipality = l.Municipality?.Name;
            e.OrpCode = l.Orp?.Code; e.Orp = l.Orp?.Name;
            e.DistrictCode = l.District?.Code; e.District = l.District?.Name;
            e.RegionCode = l.Region?.Code; e.Region = l.Region?.Name;
            if (l.IsComplete) { e.AdminStatus = CatalogAdminStatus.Resolved; e.AdminSource = SourceName; e.AdminResolvedAt = DateTime.UtcNow; }
        }
        await db.SaveChangesAsync();
    }
}
