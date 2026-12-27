using System.Globalization;
using System.IO.Compression;
using Microsoft.AspNetCore.Components.Authorization;
using OrdoHuberti.Data;
using OrdoHuberti.Shared.Models;
using OrdoHuberti.Shared.Services;

namespace OrdoHuberti.Web.Services;

/// <summary>Vytváří zálohy obou databází (data aplikace a přihlašovací účty) do složky App_Data\backups.</summary>
public sealed class BackupStore
{
    private const string Format = "yyyyMMdd-HHmmss";
    private readonly ServerPaths _paths;
    private readonly SemaphoreSlim _lock = new(1, 1);

    public BackupStore(ServerPaths paths) => _paths = paths;

    public async Task<IReadOnlyList<BackupInfo>> ListAsync()
    {
        await _lock.WaitAsync();
        try
        {
            if (!Directory.Exists(_paths.BackupDirectory)) return Array.Empty<BackupInfo>();
            return Directory.EnumerateDirectories(_paths.BackupDirectory)
                .Select(d => new DirectoryInfo(d))
                .Where(d => TryParse(d.Name, out _))
                .OrderByDescending(d => d.Name)
                .Select(d => new BackupInfo(d.Name, ParseUtc(d.Name), d.EnumerateFiles().Sum(f => f.Length)))
                .ToList();
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<BackupInfo> CreateAsync(int keep = 0)
    {
        await _lock.WaitAsync();
        try
        {
            var name = DateTime.UtcNow.ToString(Format, CultureInfo.InvariantCulture);
            var dir = Path.Combine(_paths.BackupDirectory, name);
            await Task.Run(() => CopyAll(dir));
            if (keep > 0) Prune(keep);
            return new BackupInfo(name, ParseUtc(name), new DirectoryInfo(dir).EnumerateFiles().Sum(f => f.Length));
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>Čerstvá záloha jako ZIP (pro stažení administrátorem).</summary>
    public async Task<byte[]> CreateZipAsync()
    {
        await _lock.WaitAsync();
        var temp = Path.Combine(Path.GetTempPath(), "ordo-" + Guid.NewGuid().ToString("N"));
        try
        {
            await Task.Run(() => CopyAll(temp));
            using var ms = new MemoryStream();
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
                foreach (var f in Directory.EnumerateFiles(temp)) zip.CreateEntryFromFile(f, Path.GetFileName(f));
            return ms.ToArray();
        }
        finally
        {
            try { Directory.Delete(temp, true); } catch (IOException) { }
            _lock.Release();
        }
    }

    public async Task<DateTime?> LastBackupAsync() => (await ListAsync()).FirstOrDefault()?.CreatedUtc;

    private void CopyAll(string dir)
    {
        Directory.CreateDirectory(dir);
        if (File.Exists(_paths.AppDatabase)) SqliteBackup.CopyTo(_paths.AppDatabase, Path.Combine(dir, Path.GetFileName(_paths.AppDatabase)));
        if (File.Exists(_paths.IdentityDatabase)) SqliteBackup.CopyTo(_paths.IdentityDatabase, Path.Combine(dir, Path.GetFileName(_paths.IdentityDatabase)));
    }

    private void Prune(int keep)
    {
        if (!Directory.Exists(_paths.BackupDirectory)) return;
        var old = Directory.EnumerateDirectories(_paths.BackupDirectory)
            .Where(d => TryParse(Path.GetFileName(d), out _))
            .OrderByDescending(d => d).Skip(keep);
        foreach (var d in old) Directory.Delete(d, true);
    }

    private static bool TryParse(string name, out DateTime utc) =>
        DateTime.TryParseExact(name, Format, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out utc);

    private static DateTime ParseUtc(string name) => TryParse(name, out var t) ? t : default;
}

/// <summary>Zálohy dostupné z webového rozhraní – jen pro administrátora.</summary>
public sealed class ServerBackup : IServerBackup
{
    private readonly BackupStore _store;
    private readonly AuthenticationStateProvider _auth;
    private readonly DemoOptions _demo;

    public ServerBackup(BackupStore store, AuthenticationStateProvider auth, DemoOptions demo)
    {
        _store = store;
        _auth = auth;
        _demo = demo;
    }

    public async Task<IReadOnlyList<BackupInfo>> ListAsync() => !_demo.Enabled && await IsAdminAsync() ? await _store.ListAsync() : Array.Empty<BackupInfo>();

    public async Task<BackupInfo> CreateAsync()
    {
        if (_demo.Enabled || !await IsAdminAsync()) throw new UnauthorizedAccessException("Zálohy může vytvářet jen administrátor.");
        return await _store.CreateAsync();
    }

    private async Task<bool> IsAdminAsync() => (await _auth.GetAuthenticationStateAsync()).User.IsAdministrator();
}

/// <summary>Pravidelné automatické zálohy (výchozí denně, uchovává se 14 posledních).</summary>
public sealed class BackupWorker : BackgroundService
{
    private readonly BackupStore _store;
    private readonly IConfiguration _config;
    private readonly ILogger<BackupWorker> _log;

    public BackupWorker(BackupStore store, IConfiguration config, ILogger<BackupWorker> log)
    {
        _store = store;
        _config = config;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_config.GetValue("Backup:Enabled", true)) return;
        var interval = TimeSpan.FromHours(Math.Max(1, _config.GetValue("Backup:IntervalHours", 24)));
        var keep = Math.Max(1, _config.GetValue("Backup:Keep", 14));

        try
        {
            await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    var last = await _store.LastBackupAsync();
                    if (last is null || DateTime.UtcNow - last >= interval)
                    {
                        var info = await _store.CreateAsync(keep);
                        _log.LogInformation("Vytvořena záloha {Name}.", info.Name);
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _log.LogError(ex, "Automatická záloha selhala.");
                }

                await Task.Delay(TimeSpan.FromMinutes(Math.Min(60, interval.TotalMinutes)), stoppingToken);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }
}
