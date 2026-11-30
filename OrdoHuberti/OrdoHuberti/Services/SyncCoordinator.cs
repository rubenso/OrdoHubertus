using Microsoft.Extensions.Logging;
using OrdoHuberti.Data;
using OrdoHuberti.Shared.Services;

namespace OrdoHuberti.Services;

/// <summary>Synchronizace zařízení se serverem: při startu, po přihlášení, po návratu do aplikace a pravidelně.</summary>
public sealed class SyncCoordinator : ISyncService, IDisposable
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);

    private readonly ApiClient _api;
    private readonly LocalSyncStore _store;
    private readonly ILogger<SyncCoordinator> _log;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private Timer? _timer;

    public SyncCoordinator(ApiClient api, LocalSyncStore store, ILogger<SyncCoordinator> log)
    {
        _api = api;
        _store = store;
        _log = log;
    }

    public bool IsSyncing { get; private set; }
    public DateTime? LastSyncUtc { get; private set; }
    public string? LastError { get; private set; }

    public event Action? StateChanged;
    public event Action? DataChanged;

    public void Start()
    {
        _timer ??= new Timer(_ => _ = SyncIfSignedInAsync(), null, TimeSpan.FromSeconds(3), Interval);
    }

    /// <summary>Synchronizuje jen přihlášeného uživatele; bez přihlášení nedělá nic.</summary>
    public async Task SyncIfSignedInAsync()
    {
        await _api.LoadAsync();
        if (_api.IsSignedIn) await SyncAsync();
    }

    public Task<SyncResult> SyncAsync() => SyncAsync(CancellationToken.None);

    public async Task<SyncResult> SyncAsync(CancellationToken ct)
    {
        if (!await _gate.WaitAsync(0, CancellationToken.None)) return new SyncResult(false, "Synchronizace už probíhá.", 0, 0, 0);
        SetState(syncing: true);
        try
        {
            await _api.LoadAsync();
            if (!_api.IsSignedIn) return Fail("Nejste přihlášeni.");

            var result = await RunAsync(ct);
            LastSyncUtc = DateTime.UtcNow;
            LastError = null;
            if (result.Received > 0 || result.Rejected > 0) DataChanged?.Invoke();
            return result;
        }
        catch (OperationCanceledException)
        {
            return Fail(ct.IsCancellationRequested ? "Synchronizace byla zrušena." : "Server neodpovídá.");
        }
        catch (HttpRequestException)
        {
            return Fail("Server není dostupný.");
        }
        catch (ApiException ex)
        {
            return Fail(ex.Message);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Synchronizace selhala.");
            return Fail("Synchronizace selhala.");
        }
        finally
        {
            _gate.Release();
            SetState(syncing: false);
        }
    }

    private async Task<SyncResult> RunAsync(CancellationToken ct)
    {
        await _api.RefreshProfileAsync(ct);
        if (_api.Profile is { } profile) await _store.EnsureTenantAsync(profile.TenantId);

        for (var attempt = 0; ; attempt++)
        {
            var (request, snapshot) = await _store.BuildRequestAsync();
            var response = await _api.SyncAsync(request, ct);
            try
            {
                var received = await _store.ApplyAsync(response, snapshot);
                return new SyncResult(true, null, request.Changes.Count, received, response.Rejected);
            }
            catch (TenantChangedException) when (attempt == 0)
            {
                // Server patří jinému spolku: místní data nelze použít, stáhne se vše znovu.
                await _store.WipeAsync();
            }
        }
    }

    private SyncResult Fail(string error)
    {
        LastError = error;
        return new SyncResult(false, error, 0, 0, 0);
    }

    private void SetState(bool syncing)
    {
        IsSyncing = syncing;
        StateChanged?.Invoke();
    }

    public void Dispose()
    {
        _timer?.Dispose();
        _gate.Dispose();
    }
}
