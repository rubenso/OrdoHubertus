using OrdoHuberti.Shared.Models;

namespace OrdoHuberti.Shared.Services;

/// <summary>Přihlášení na zařízení. Web se přihlašuje cookie stránkou /login, mobil přes API.</summary>
public interface IAuthService
{
    /// <summary>True, pokud se přihlášení provádí přímo v aplikaci (mobil); web přesměrovává na /login.</summary>
    bool SupportsInlineLogin { get; }
    string? ServerUrl { get; }
    Task<string?> LoginAsync(string serverUrl, string email, string password);
    Task LogoutAsync();
}

public record SyncResult(bool Success, string? Error, int Sent, int Received, int Rejected);

/// <summary>Synchronizace s centrálním serverem (jen mobilní aplikace).</summary>
public interface ISyncService
{
    bool IsSyncing { get; }
    DateTime? LastSyncUtc { get; }
    string? LastError { get; }
    event Action? StateChanged;

    /// <summary>Vyvolá se po úspěšné synchronizaci, která přinesla změny.</summary>
    event Action? DataChanged;

    Task<SyncResult> SyncAsync();
}

/// <summary>Záloha a obnova lokální databáze zařízení.</summary>
public interface IBackupService
{
    Task ExportAsync();

    /// <summary>Vybere soubor zálohy a obnoví ho. Vrací chybu, nebo null (vyžaduje restart aplikace).</summary>
    Task<string?> RestoreAsync();
}

/// <summary>Správa uživatelských účtů (jen webový server).</summary>
public interface IAccountAdmin
{
    Task<string?> GetAccountEmailAsync(Guid memberId);

    /// <summary>Vytvoří účet k členovi, případně nastaví nové heslo. Vrací chybu, nebo null.</summary>
    Task<string?> SetAccountAsync(Guid memberId, string email, string password);

    /// <summary>Založí účet (pokud chybí), případně upraví e-mail, a pošle e-mailem odkaz na nastavení hesla. Vrací chybu, nebo null.</summary>
    Task<string?> SendPasswordLinkAsync(Guid memberId, string email, string appUrl);
}

/// <summary>Odeslání přístupových údajů novému uživateli e-mailem (jen webový server).</summary>
public interface IWelcomeMailer
{
    /// <summary>false, pokud server nemá nastavený SMTP (sekce Email v konfiguraci).</summary>
    bool IsConfigured { get; }

    /// <summary>Pošle členovi odkaz na aplikaci, přihlašovací e-mail a heslo. Vrací chybu, nebo null.</summary>
    Task<string?> SendAsync(string toEmail, string fullName, string loginEmail, string password, string appUrl);

    /// <summary>Pošle libovolnou zprávu. Vrací chybu, nebo null.</summary>
    Task<string?> SendMessageAsync(string toEmail, string subject, string body);
}

public record BackupInfo(string Name, DateTime CreatedUtc, long SizeBytes);

/// <summary>Zálohy databází na serveru.</summary>
public interface IServerBackup
{
    Task<IReadOnlyList<BackupInfo>> ListAsync();
    Task<BackupInfo> CreateAsync();
}
