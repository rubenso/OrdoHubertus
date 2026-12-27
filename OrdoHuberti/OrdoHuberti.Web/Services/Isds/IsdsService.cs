using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using OrdoHuberti.Data;
using OrdoHuberti.Shared.Models;
using OrdoHuberti.Shared.Services;

namespace OrdoHuberti.Web.Services.Isds;

/// <summary>Nastavení datové schránky bez hesla; heslo se nikdy nevrací.</summary>
public sealed record IsdsSettingsView(IsdsEnvironment Environment, string Login, bool HasPassword, string? OwnBoxId, string? OwnBoxName,
    string? DefaultRecipientBoxId, string? DefaultRecipientName, DateTime? LastTestAt, bool? LastTestOk, string? LastTestMessage);

public sealed record IsdsTestResult(bool Ok, string Message);

/// <summary>
/// Datová schránka honitby: uložení přístupu (heslo zašifrované), test spojení, seznamy zpráv a odeslání.
/// Všechny operace smí provést jen hospodář nebo předseda aktivní honitby.
/// </summary>
public sealed partial class IsdsService
{
    private static readonly SemaphoreSlim SendGate = new(1, 1);
    private static readonly string[] BlockedExtensions = [".exe", ".bat", ".cmd", ".com", ".scr", ".msi", ".dll", ".js", ".vbs", ".ps1", ".jar"];

    private readonly IDbContextFactory<AppDbContext> _factory;
    private readonly ITenantContext _tenant;
    private readonly IDataProtector _protector;
    private readonly IsdsClient _client;
    private readonly FilledForms.FilledFormService _forms;

    public IsdsService(IDbContextFactory<AppDbContext> factory, ITenantContext tenant, IDataProtectionProvider protection, IsdsClient client,
        FilledForms.FilledFormService forms)
    {
        _factory = factory;
        _tenant = tenant;
        _protector = protection.CreateProtector("OrdoHuberti.Isds.Password.v1");
        _client = client;
        _forms = forms;
    }

    [GeneratedRegex("^[a-z0-9]{7}$")]
    private static partial Regex BoxIdPattern();

    public static bool IsValidBoxId(string? id) => id is not null && BoxIdPattern().IsMatch(id);

    private async Task<(AppDbContext Db, Member Member)> AuthorizeAsync(ClaimsPrincipal principal)
    {
        var db = await _factory.CreateDbContextAsync();
        try
        {
            if (principal.Identity?.IsAuthenticated != true || _tenant.Current.Id == Guid.Empty || principal.GetTenantId() != _tenant.Current.Id ||
                principal.GetMemberId() is not { } memberId)
                throw new UnauthorizedAccessException();

            var member = await db.Members.AsNoTracking().SingleOrDefaultAsync(m => m.Id == memberId && m.TenantId == _tenant.Current.Id);
            if (member is null || !Policies.IsManage(member.Role)) throw new UnauthorizedAccessException();
            return (db, member);
        }
        catch
        {
            await db.DisposeAsync();
            throw;
        }
    }

    private string? Unprotect(IsdsAccount account)
    {
        if (string.IsNullOrEmpty(account.ProtectedPassword)) return null;
        try
        {
            var plain = _protector.Unprotect(account.ProtectedPassword);
            var prefix = account.TenantId.ToString("N") + "\n";
            return plain.StartsWith(prefix, StringComparison.Ordinal) ? plain[prefix.Length..] : null;
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            return null;
        }
    }

    private async Task<(IsdsAccount Account, string Password)> CredentialsAsync(AppDbContext db)
    {
        var account = await db.IsdsAccounts.SingleOrDefaultAsync(a => a.TenantId == _tenant.Current.Id)
            ?? throw new IsdsException("Datová schránka není nastavena.");
        var password = Unprotect(account);
        if (password is null || account.Login.Length == 0)
            throw new IsdsException("Heslo datové schránky se nepodařilo načíst. Zadejte ho prosím znovu v nastavení.");
        return (account, password);
    }

    public async Task<IsdsSettingsView> GetSettingsAsync(ClaimsPrincipal principal)
    {
        var (db, _) = await AuthorizeAsync(principal);
        await using (db)
        {
            var a = await db.IsdsAccounts.AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == _tenant.Current.Id);
            return a is null
                ? new IsdsSettingsView(IsdsEnvironment.Production, "", false, null, null, null, null, null, null, null)
                : new IsdsSettingsView(a.Environment, a.Login, !string.IsNullOrEmpty(a.ProtectedPassword), a.OwnBoxId, a.OwnBoxName,
                    a.DefaultRecipientBoxId, a.DefaultRecipientName, a.LastTestAt, a.LastTestOk, a.LastTestMessage);
        }
    }

    public async Task SaveSettingsAsync(ClaimsPrincipal principal, IsdsEnvironment environment, string login, string? password,
        string? recipientBoxId, string? recipientName)
    {
        var (db, _) = await AuthorizeAsync(principal);
        await using (db)
        {
            login = (login ?? "").Trim();
            if (login.Length is 0 or > 100 || login.Any(char.IsControl)) throw new IsdsException("Zadejte přihlašovací jméno do datové schránky.");
            if (password is { Length: > 200 }) throw new IsdsException("Heslo je příliš dlouhé.");
            if (!Enum.IsDefined(environment)) throw new IsdsException("Neznámé prostředí.");

            recipientBoxId = string.IsNullOrWhiteSpace(recipientBoxId) ? null : recipientBoxId.Trim().ToLowerInvariant();
            if (recipientBoxId is not null && !IsValidBoxId(recipientBoxId))
                throw new IsdsException("ID datové schránky příjemce má 7 znaků (písmena a čísla).");
            recipientName = string.IsNullOrWhiteSpace(recipientName) ? null : Truncate(recipientName.Trim(), 200);

            var a = await db.IsdsAccounts.SingleOrDefaultAsync(x => x.TenantId == _tenant.Current.Id);
            var hasNewPassword = !string.IsNullOrEmpty(password);
            var identityChanged = a is null || a.Environment != environment || !string.Equals(a.Login, login, StringComparison.Ordinal);
            if (!hasNewPassword && (a is null || identityChanged || string.IsNullOrEmpty(a.ProtectedPassword)))
                throw new IsdsException("Zadejte heslo do datové schránky.");

            if (a is null)
            {
                a = new IsdsAccount { TenantId = _tenant.Current.Id };
                db.IsdsAccounts.Add(a);
            }

            a.Environment = environment;
            a.Login = login;
            if (hasNewPassword) a.ProtectedPassword = _protector.Protect(a.TenantId.ToString("N") + "\n" + password);
            if (identityChanged || hasNewPassword)
            {
                a.OwnBoxId = null;
                a.OwnBoxName = null;
                a.LastTestAt = null;
                a.LastTestOk = null;
                a.LastTestMessage = null;
            }
            a.DefaultRecipientBoxId = recipientBoxId;
            a.DefaultRecipientName = recipientName;
            a.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
        }
    }

    public async Task<IsdsTestResult> TestAsync(ClaimsPrincipal principal)
    {
        var (db, _) = await AuthorizeAsync(principal);
        await using (db)
        {
            var (account, password) = await CredentialsAsync(db);
            string message;
            bool ok;
            try
            {
                var info = await _client.GetBoxInfoAsync(account.Environment, account.Login, password);
                account.OwnBoxId = info.BoxId;
                account.OwnBoxName = Truncate(info.Name, 200);
                ok = true;
                message = $"Přihlášení je v pořádku. Datová schránka {info.BoxId} ({info.Name}). " +
                    $"Právo odesílat zprávy: {(info.CanSend ? "ano" : "ne")}, prohlížet seznamy zpráv: {(info.CanList ? "ano" : "ne")}.";
            }
            catch (IsdsException ex)
            {
                ok = false;
                message = ex.Message;
            }

            account.LastTestAt = DateTime.UtcNow;
            account.LastTestOk = ok;
            account.LastTestMessage = Truncate(message, 500);
            await db.SaveChangesAsync();
            return new IsdsTestResult(ok, message);
        }
    }

    public async Task<List<IsdsMessageInfo>> ListAsync(ClaimsPrincipal principal, bool received, DateTime from, DateTime to)
    {
        var (db, _) = await AuthorizeAsync(principal);
        await using (db)
        {
            var (account, password) = await CredentialsAsync(db);
            var list = await _client.ListMessagesAsync(account.Environment, account.Login, password, received, from, to.Date.AddDays(1).AddSeconds(-1));
            return list.OrderByDescending(m => m.DeliveryTime ?? m.AcceptanceTime ?? DateTime.MinValue).ToList();
        }
    }

    public async Task<List<IsdsSentMessage>> SentLogAsync(ClaimsPrincipal principal, int take = 50)
    {
        var (db, _) = await AuthorizeAsync(principal);
        await using (db)
        {
            var rows = await db.IsdsSentMessages.AsNoTracking().Where(m => m.TenantId == _tenant.Current.Id).ToListAsync();
            return rows.OrderByDescending(m => m.SentAt).Take(take).ToList();
        }
    }

    /// <summary>Vyplněný tiskopis jako příloha: Mysl 8 za měsíc, Mysl 1 až 7 za hospodářský rok.</summary>
    public async Task<IsdsAttachment> FormAttachmentAsync(ClaimsPrincipal principal, int formNo, int year, int month)
    {
        var (db, _) = await AuthorizeAsync(principal);
        await using (db)
        {
            if (formNo is < 1 or > 8) throw new IsdsException("Neznámý tiskopis.");
            var form = formNo == 8 ? await _forms.Mysl8Async(year, month) : await _forms.PlanFormAsync(formNo, year);
            if (form.Pdf is null) throw new IsdsException(form.Error ?? $"Tiskopis Mysl {formNo} se nepodařilo vyplnit.");
            return new IsdsAttachment(form.FileName, "application/pdf", form.Pdf);
        }
    }

    public async Task<string> SendAsync(ClaimsPrincipal principal, string recipientBoxId, string? recipientName, string subject, string? toHands,
        IReadOnlyList<IsdsAttachment> files)
    {
        var (db, member) = await AuthorizeAsync(principal);
        await using (db)
        {
            recipientBoxId = (recipientBoxId ?? "").Trim().ToLowerInvariant();
            subject = (subject ?? "").Trim();
            if (!IsValidBoxId(recipientBoxId)) throw new IsdsException("ID datové schránky příjemce má 7 znaků (písmena a čísla).");
            if (subject.Length is 0 or > 255 || subject.Any(char.IsControl)) throw new IsdsException("Předmět zprávy je povinný a smí mít nejvýše 255 znaků.");
            if (toHands is { Length: > 30 }) throw new IsdsException("Do vlastních rukou smí mít nejvýše 30 znaků.");
            if (toHands is not null && toHands.Any(char.IsControl)) throw new IsdsException("Pole „K rukám“ obsahuje nepovolené znaky.");
            ValidateFiles(files);

            await SendGate.WaitAsync();
            try
            {
                var (account, password) = await CredentialsAsync(db);
                var id = await _client.SendMessageAsync(account.Environment, account.Login, password, recipientBoxId, subject, toHands, null, files);
                db.IsdsSentMessages.Add(new IsdsSentMessage
                {
                    TenantId = _tenant.Current.Id,
                    MessageId = id,
                    RecipientBoxId = recipientBoxId,
                    RecipientName = string.IsNullOrWhiteSpace(recipientName) ? null : Truncate(recipientName.Trim(), 200),
                    Subject = subject,
                    Attachments = Truncate(string.Join(", ", files.Select(f => f.FileName)), 1000),
                    SentByMemberId = member.Id,
                    SentByName = member.FullName,
                    Environment = account.Environment
                });
                await db.SaveChangesAsync();
                return id;
            }
            finally
            {
                SendGate.Release();
            }
        }
    }

    private static void ValidateFiles(IReadOnlyList<IsdsAttachment> files)
    {
        if (files.Count == 0) throw new IsdsException("Přiložte alespoň jeden soubor.");
        if (files.Count > IsdsClient.MaxFiles) throw new IsdsException($"Zpráva smí mít nejvýše {IsdsClient.MaxFiles} příloh.");
        long total = 0;
        foreach (var f in files)
        {
            var name = f.FileName;
            if (string.IsNullOrWhiteSpace(name) || name.Length > 255 || name.Any(char.IsControl) || name.IndexOfAny(['/', '\\', ':', '*', '?', '"', '<', '>', '|']) >= 0)
                throw new IsdsException($"Název souboru „{name}“ není povolený.");
            if (BlockedExtensions.Contains(Path.GetExtension(name).ToLowerInvariant()))
                throw new IsdsException($"Soubor „{name}“ má typ, který datové schránky nepřijímají.");
            if (f.Content.Length == 0) throw new IsdsException($"Soubor „{name}“ je prázdný.");
            total += f.Content.Length;
        }
        if (total > IsdsClient.MaxTotalBytes) throw new IsdsException("Součet velikostí příloh smí být nejvýše 20 MB.");
    }

    public static string MimeFor(string fileName) => Path.GetExtension(fileName).ToLowerInvariant() switch
    {
        ".pdf" => "application/pdf",
        ".xml" => "application/xml",
        ".txt" => "text/plain",
        ".csv" => "text/csv",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".png" => "image/png",
        ".zip" => "application/zip",
        ".doc" => "application/msword",
        ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        ".xls" => "application/vnd.ms-excel",
        ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        _ => "application/octet-stream"
    };

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];
}
