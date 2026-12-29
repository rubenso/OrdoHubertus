namespace OrdoHuberti.Control.Services;

/// <summary>Spouští import a doplnění zařazení na pozadí (nezávisle na stránce) a drží stav pro zobrazení průběhu.</summary>
public sealed class CatalogJobService(CatalogImportService import, CatalogAdminService admin)
{
    private readonly object _gate = new();
    private CancellationTokenSource? _cts;

    public bool Running { get; private set; }
    public string? JobName { get; private set; }
    public CatalogProgress? Progress { get; private set; }
    public string? LastResult { get; private set; }
    public string? LastError { get; private set; }
    public event Action? Changed;

    public bool StartImport(bool forceDownload) => Start("Import honiteb (NLI/ÚHÚL)", async (p, ct) =>
    {
        var r = await import.ImportAsync(forceDownload, p, ct);
        return $"Import: numberMatched {r.NumberMatched}, přečteno záznamů {r.RowsRead}, unikátních kódů {r.UniqueCodes}, identických duplicitních řádků ve zdroji {r.DuplicateRows}, kódů s konfliktem {r.ConflictingCodes}, chybí {r.Missing} " +
               $"(nových {r.Created}, přepsaných {r.Updated}, přeskočených {r.Skipped}, střed mimo plochu {r.PointOutside}). Průchody: {string.Join("; ", r.Passes)}." +
               (r.Warning is null ? "" : " VAROVÁNÍ: " + r.Warning);
    });

    public bool StartAdminResolve() => Start("Doplnění zařazení (ČÚZK RUIAN)", async (p, ct) =>
    {
        var r = await admin.ResolveMissingAsync(p, ct);
        return $"Zařazení: doplněno {r.Resolved} z {r.Candidates}, bez výsledku {r.Empty}, chyb spojení {r.Failed}. Neúspěšné lze zopakovat.";
    });

    public void Cancel() { lock (_gate) _cts?.Cancel(); }

    private bool Start(string name, Func<IProgress<CatalogProgress>, CancellationToken, Task<string>> work)
    {
        lock (_gate)
        {
            if (Running) return false;
            Running = true; JobName = name; Progress = null; LastResult = null; LastError = null;
            _cts = new CancellationTokenSource();
        }
        Changed?.Invoke();
        var ct = _cts.Token;
        _ = Task.Run(async () =>
        {
            try
            {
                var progress = new Progress<CatalogProgress>(p => { Progress = p; Changed?.Invoke(); });
                LastResult = await work(progress, ct);
            }
            catch (OperationCanceledException) { LastError = "Zrušeno. Dosud uložené záznamy zůstaly v katalogu."; }
            catch (Exception ex) { LastError = ex.Message; }
            finally { lock (_gate) Running = false; Changed?.Invoke(); }
        });
        return true;
    }
}
