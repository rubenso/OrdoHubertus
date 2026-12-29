using System.IO.Compression;
using Microsoft.Data.Sqlite;

namespace OrdoHuberti.Control.Services;

public sealed record BackupInfo(string Name, DateTime At, long Size);

/// <summary>
/// Záloha řídicí databáze (a volitelně databází instancí) do ZIP souboru. Používá VACUUM INTO, takže je záloha
/// konzistentní i za běhu a nezamyká databázi. Cíl: Control:BackupDirectory, jinak složka OneDrive, jinak App_Data\backups.
/// </summary>
public sealed class BackupService(ControlPaths paths, IConfiguration config, ILogger<BackupService> log)
{
    private const string Prefix = "ordo-control-";
    private readonly SemaphoreSlim gate = new(1, 1);

    public string BackupDirectory
    {
        get
        {
            if (config["Control:BackupDirectory"] is { Length: > 0 } configured) return Path.GetFullPath(configured);
            var oneDrive = Environment.GetEnvironmentVariable("OneDrive");
            return !string.IsNullOrEmpty(oneDrive) && Directory.Exists(oneDrive)
                ? Path.Combine(oneDrive, "OrdoHuberti-Control-zalohy")
                : Path.Combine(paths.Root, "backups");
        }
    }

    // Databáze instancí obsahují osobní údaje členů, proto se do zálohy dávají jen na výslovné zapnutí.
    public bool IncludeInstances => config.GetValue<bool>("Control:BackupIncludeInstances");
    public int Keep => Math.Max(1, config.GetValue("Control:BackupKeep", 30));

    public IReadOnlyList<BackupInfo> List()
    {
        var dir = BackupDirectory;
        if (!Directory.Exists(dir)) return [];
        return new DirectoryInfo(dir).GetFiles(Prefix + "*.zip")
            .OrderByDescending(f => f.LastWriteTime).Select(f => new BackupInfo(f.Name, f.LastWriteTime, f.Length)).ToList();
    }

    public async Task<BackupInfo> RunAsync(CancellationToken ct = default)
    {
        await gate.WaitAsync(ct);
        var temp = Path.Combine(Path.GetTempPath(), "oh-backup-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(temp);
            await SnapshotAsync(paths.ControlDatabase, Path.Combine(temp, "control.db"), ct);
            if (IncludeInstances && Directory.Exists(paths.InstancesRoot))
            {
                foreach (var db in Directory.EnumerateFiles(paths.InstancesRoot, "ordohuberti.db", SearchOption.AllDirectories))
                {
                    var slug = Path.GetFileName(Path.GetDirectoryName(db))!;
                    var dir = Path.Combine(temp, "instances", slug);
                    Directory.CreateDirectory(dir);
                    await SnapshotAsync(db, Path.Combine(dir, "ordohuberti.db"), ct);
                }
            }

            var target = BackupDirectory;
            Directory.CreateDirectory(target);
            var name = $"{Prefix}{DateTime.Now:yyyyMMdd-HHmmss}.zip";
            var final = Path.Combine(target, name);
            var part = final + ".part";
            ZipFile.CreateFromDirectory(temp, part, CompressionLevel.Optimal, includeBaseDirectory: false);
            File.Move(part, final);
            Prune(target);
            log.LogInformation("Záloha Controlu vytvořena: {File}", final);
            return new BackupInfo(name, DateTime.Now, new FileInfo(final).Length);
        }
        finally
        {
            try { Directory.Delete(temp, recursive: true); } catch { }
            gate.Release();
        }
    }

    private static async Task SnapshotAsync(string source, string destination, CancellationToken ct)
    {
        await using var connection = new SqliteConnection($"Data Source={source};Mode=ReadOnly;Pooling=False");
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = $"VACUUM INTO '{destination.Replace("'", "''")}'";
        await command.ExecuteNonQueryAsync(ct);
    }

    private void Prune(string dir)
    {
        foreach (var old in new DirectoryInfo(dir).GetFiles(Prefix + "*.zip").OrderByDescending(f => f.LastWriteTime).Skip(Keep))
        {
            try { old.Delete(); } catch (IOException ex) { log.LogWarning(ex, "Starou zálohu {File} nelze smazat", old.Name); }
        }
    }
}

/// <summary>Po startu a pak každou hodinu zkontroluje, zda je poslední záloha starší než 24 hodin, a případně ji vytvoří.</summary>
public sealed class BackupScheduler(BackupService backup, ILogger<BackupScheduler> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(20), stoppingToken); } catch (OperationCanceledException) { return; }
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var last = backup.List().FirstOrDefault();
                if (last is null || DateTime.Now - last.At > TimeSpan.FromHours(24)) await backup.RunAsync(stoppingToken);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) { log.LogError(ex, "Automatická záloha Controlu selhala"); }
            try { await Task.Delay(TimeSpan.FromHours(1), stoppingToken); } catch (OperationCanceledException) { return; }
        }
    }
}
