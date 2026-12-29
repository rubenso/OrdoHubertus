using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace OrdoHuberti.ControlApp;

/// <summary>Nastavení připojení. Klíč API se ukládá šifrovaný pro aktuálního uživatele Windows (DPAPI).</summary>
public sealed class AppSettings
{
    public string BaseUrl { get; set; } = "http://localhost:60338";
    public string ApiKey { get; set; } = "";

    static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OrdoHuberti.ControlApp", "settings.json");

    sealed record Stored(string BaseUrl, string? ProtectedKey);

    public static AppSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return new AppSettings();
            var s = JsonSerializer.Deserialize<Stored>(File.ReadAllText(FilePath));
            if (s is null) return new AppSettings();
            var key = "";
            if (!string.IsNullOrEmpty(s.ProtectedKey))
                key = Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(s.ProtectedKey), null, DataProtectionScope.CurrentUser));
            return new AppSettings { BaseUrl = s.BaseUrl, ApiKey = key };
        }
        catch
        {
            return new AppSettings();
        }
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var protectedKey = string.IsNullOrEmpty(ApiKey) ? null
            : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(ApiKey), null, DataProtectionScope.CurrentUser));
        File.WriteAllText(FilePath, JsonSerializer.Serialize(new Stored(BaseUrl, protectedKey)));
    }
}
