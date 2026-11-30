using OrdoHuberti.Data;
using OrdoHuberti.Shared.Services;

namespace OrdoHuberti.Services;

/// <summary>Záloha lokální databáze do souboru a obnova z něj. Přihlašovací tokeny součástí zálohy nejsou.</summary>
public sealed class MobileBackupService : IBackupService
{
    private readonly OrdoDataOptions _options;

    public MobileBackupService(OrdoDataOptions options) => _options = options;

    public async Task ExportAsync()
    {
        // Záloha obsahuje osobní údaje členů, proto se po sdílení dočasné soubory z minulých záloh mažou.
        foreach (var old in Directory.EnumerateFiles(FileSystem.CacheDirectory, "ordohuberti-zaloha-*.db"))
        {
            try { File.Delete(old); } catch (IOException) { }
        }

        var path = Path.Combine(FileSystem.CacheDirectory, $"ordohuberti-zaloha-{DateTime.Now:yyyyMMdd-HHmmss}.db");
        await Task.Run(() => SqliteBackup.CopyTo(_options.DatabasePath, path));
        await Share.Default.RequestAsync(new ShareFileRequest
        {
            Title = "Záloha OrdoHuberti",
            File = new ShareFile(path)
        });
    }

    public async Task<string?> RestoreAsync()
    {
        var picked = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Vyberte soubor zálohy" });
        if (picked is null) return "Obnova byla zrušena.";

        var temp = Path.Combine(FileSystem.CacheDirectory, "ordohuberti-obnova.db");
        try
        {
            await using (var input = await picked.OpenReadAsync())
            await using (var output = File.Create(temp))
            {
                await input.CopyToAsync(output);
            }
            return await Task.Run(() => SqliteBackup.Restore(temp, _options.DatabasePath));
        }
        finally
        {
            try { File.Delete(temp); } catch (IOException) { }
        }
    }
}
