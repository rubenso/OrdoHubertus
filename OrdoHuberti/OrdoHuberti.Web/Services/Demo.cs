using System.Collections.Concurrent;
using System.Globalization;
using System.Net.Mail;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OrdoHuberti.Data;
using OrdoHuberti.Shared.Services;

namespace OrdoHuberti.Web.Services;

/// <summary>Nastavení dema (sekce Demo). Demo běží jako samostatná instance Webu s vlastními databázemi.</summary>
public sealed class DemoOptions
{
    public bool Enabled { get; set; }
    public int ActiveDays { get; set; } = 30;
    public int GraceDays { get; set; } = 14;
    public int MaxActive { get; set; } = 300;
    public int MaxPerIpPerDay { get; set; } = 5;
    public int CheckIntervalSeconds { get; set; } = 3600;

    /// <summary>Klíč pro správu dem z Controlu (Demo:AdminKey, nejméně 24 znaků); prázdný klíč správu vypíná.</summary>
    public string? AdminKey { get; set; }
}

/// <summary>Demo v seznamu pro provozovatele (sdílený tvar s DemoDto v Controlu).</summary>
public sealed record DemoAdminDto(Guid Id, string Email, string TenantName, string? UhulCode, DateTime CreatedAt, DateTime ExpiresAt, bool Locked, int DaysLeft);

/// <summary>Zájemce o demo; žije v databázi přihlašovacích účtů vedle účtu, který patří k jeho ukázkové honitbě.</summary>
public class DemoSignup
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public string UserId { get; set; } = "";
    public string Email { get; set; } = "";
    public string TenantName { get; set; } = "";
    public string? UhulCode { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAt { get; set; }
    public DateTime? Reminder7SentAt { get; set; }
    public DateTime? Reminder1SentAt { get; set; }
    public DateTime? LockedAt { get; set; }
}

public sealed record DemoGround(string UhulCode, string Name, decimal AreaHa, string Region, string District, string Municipality, double Latitude, double Longitude, int Zoom)
{
    internal string Key { get; init; } = "";
    public string Label => $"{Name} – {Municipality}, {District} ({UhulCode})";
}

/// <summary>Katalog honiteb pro výběr v demu (veřejný registr ÚHÚL); načte se jednou při prvním použití.</summary>
public sealed class DemoCatalog
{
    private readonly Lazy<IReadOnlyList<DemoGround>> _all = new(Load);

    public IReadOnlyList<DemoGround> All => _all.Value;

    public DemoGround? Find(string? code) =>
        string.IsNullOrWhiteSpace(code) ? null : All.FirstOrDefault(g => g.UhulCode == code.Trim());

    public IReadOnlyList<DemoGround> Search(string? query, int take = 10)
    {
        var q = Normalize(query);
        if (q.Length < 2) return [];
        return All.Where(g => g.Key.Contains(q, StringComparison.Ordinal)).Take(take).ToList();
    }

    /// <summary>Z textu z pole vybere honitbu: buď podle kódu v závorce, nebo podle samotného kódu.</summary>
    public DemoGround? Resolve(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var m = Regex.Match(text, @"\b(\d{10})\b");
        return m.Success ? Find(m.Groups[1].Value) : null;
    }

    // Soubor vzniká skriptem Data\export-katalog.py z databáze Controlu (honitby i hranice).
    private static string FilePath => Path.Combine(AppContext.BaseDirectory, "Data", "katalog-honitby.db");

    private static string ConnectionString => new SqliteConnectionStringBuilder { DataSource = FilePath, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString();

    /// <summary>Hranice honitby (GeoJSON) z katalogu; čte se jen pro vybranou honitbu.</summary>
    public string? BoundaryOf(string uhulCode)
    {
        if (!File.Exists(FilePath)) return null;
        using var connection = new SqliteConnection(ConnectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT GeoJson FROM Hranice WHERE UhulCode = $code";
        command.Parameters.AddWithValue("$code", uhulCode);
        return command.ExecuteScalar() as string;
    }

    private static IReadOnlyList<DemoGround> Load()
    {
        if (!File.Exists(FilePath)) return [];
        var list = new List<DemoGround>();
        using var connection = new SqliteConnection(ConnectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT UhulCode, Name, AreaHa, Region, District, Municipality, Latitude, Longitude, Zoom FROM Honitba";
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var g = new DemoGround(reader.GetString(0), reader.GetString(1), (decimal)reader.GetDouble(2), reader.GetString(3), reader.GetString(4),
                reader.GetString(5), reader.GetDouble(6), reader.GetDouble(7), reader.GetInt32(8));
            list.Add(g with { Key = Normalize($"{g.Name} {g.Municipality} {g.District} {g.UhulCode}") });
        }
        return list;
    }

    internal static string Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var sb = new StringBuilder();
        foreach (var c in text.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
        return sb.ToString();
    }
}

public sealed record DemoRequest(string? Honitba, string? SpolekName, string? HospodarName, string? Email, bool Consent, bool SampleData = true);

/// <summary>Výsledek registrace: chyba, nebo e-mail s odkazem (MailSent), nebo jednorázově zobrazené heslo.</summary>
public sealed record DemoResult(string? Error, string? Email = null, bool MailSent = false, string? Password = null, DateTime? ExpiresAt = null, bool SampleData = true);

public sealed class DemoService
{
    private static readonly TimeSpan IpWindow = TimeSpan.FromDays(1);

    private readonly DemoOptions _options;
    private readonly DemoCatalog _catalog;
    private readonly IDbContextFactory<AppDbContext> _factory;
    private readonly IServiceScopeFactory _scopes;
    private readonly TenantDirectory _directory;
    private readonly PasswordLinks _links;
    private readonly ILogger<DemoService> _log;
    private readonly ConcurrentDictionary<string, List<DateTime>> _byIp = new();
    private readonly SemaphoreSlim _gate = new(1, 1);

    public DemoService(DemoOptions options, DemoCatalog catalog, IDbContextFactory<AppDbContext> factory, IServiceScopeFactory scopes,
        TenantDirectory directory, PasswordLinks links, ILogger<DemoService> log)
    {
        _options = options;
        _catalog = catalog;
        _factory = factory;
        _scopes = scopes;
        _directory = directory;
        _links = links;
        _log = log;
    }

    public async Task<DemoResult> RegisterAsync(DemoRequest request, string? ip, string appUrl)
    {
        if (!_options.Enabled) return new("Demo není na této adrese dostupné.");

        var ground = _catalog.Resolve(request.Honitba);
        var spolek = request.SpolekName?.Trim() ?? "";
        var hospodar = request.HospodarName?.Trim() ?? "";
        var email = request.Email?.Trim() ?? "";

        if (ground is null) return new("Vyberte honitbu ze seznamu (začněte psát název, obec nebo kód).");
        if (spolek.Length < 3 || spolek.Length > 80) return new("Zadejte název spolku (3 až 80 znaků).");
        if (hospodar.Length < 3 || hospodar.Length > 80) return new("Zadejte jméno hospodáře.");
        if (!IsEmail(email)) return new("Zadejte platný e-mail.");
        if (!request.Consent) return new("Potvrďte, že rozumíte podmínkám dema.");
        if (!AllowIp(ip)) return new("Z této adresy bylo dnes založeno příliš mnoho dem. Zkuste to zítra.");

        // Registrace běží po jedné: hlídá se počet dem a jedno demo na e-mail.
        await _gate.WaitAsync();
        try
        {
            await using var scope = _scopes.CreateAsyncScope();
            var auth = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();

            if (await auth.DemoSignups.CountAsync() >= _options.MaxActive)
                return new("Kapacita dema je právě zaplněná. Zkuste to prosím později.");
            if (await users.FindByEmailAsync(email) is not null)
                return new("Pro tento e-mail už účet existuje. Přihlaste se, nebo použijte „Zapomenuté heslo“.");

            var tenantName = await UniqueNameAsync(spolek);
            var tenantId = DatabaseSeeder.ProvisionTenant(_factory, new ProvisionRequest(
                tenantName, null, ground.Name, ground.UhulCode, ground.AreaHa, ground.Latitude, ground.Longitude,
                hospodar, email, null, MapZoom: ground.Zoom, BoundaryGeoJson: _catalog.BoundaryOf(ground.UhulCode), Region: ground.Region, District: ground.District, Municipality: ground.Municipality));

            try
            {
                if (request.SampleData) TestDataSeeder.Seed(_factory, tenantId);

                Guid? memberId;
                await using (var db = await _factory.CreateDbContextAsync())
                    memberId = await db.Members.Where(m => m.TenantId == tenantId && m.Email == email).Select(m => (Guid?)m.Id).FirstOrDefaultAsync();

                var password = AccountSeeder.GeneratePassword();
                var user = new AppUser { UserName = email, Email = email, EmailConfirmed = true, MemberId = memberId, TenantId = tenantId };
                var created = await users.CreateAsync(user, password);
                if (!created.Succeeded)
                    throw new InvalidOperationException(string.Join("; ", created.Errors.Select(e => e.Description)));

                var expires = DateTime.UtcNow.AddDays(_options.ActiveDays);
                auth.DemoSignups.Add(new DemoSignup { TenantId = tenantId, UserId = user.Id, Email = email, TenantName = tenantName, UhulCode = ground.UhulCode, ExpiresAt = expires });
                await auth.SaveChangesAsync();
                _directory.Invalidate();

                if (_links.IsConfigured)
                {
                    var error = await _links.SendAsync(email, appUrl, isNewAccount: true);
                    if (error is null) return new(null, email, MailSent: true, ExpiresAt: expires, SampleData: request.SampleData);
                    _log.LogWarning("Odkaz pro demo se nepodařilo odeslat: {Error}", error);
                }

                return new(null, email, Password: password, ExpiresAt: expires, SampleData: request.SampleData);
            }
            catch (Exception ex)
            {
                _log.LogError(ex, "Založení dema selhalo, ukázková honitba se odstraní.");
                await PurgeTenantAsync(tenantId);
                _directory.Invalidate();
                return new("Demo se nepodařilo založit. Zkuste to prosím znovu.");
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<List<DemoAdminDto>> ListAsync()
    {
        await using var scope = _scopes.CreateAsyncScope();
        var auth = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
        var now = DateTime.UtcNow;
        var rows = await auth.DemoSignups.AsNoTracking().OrderBy(s => s.ExpiresAt).ToListAsync();
        return rows.Select(s => new DemoAdminDto(s.Id, s.Email, s.TenantName, s.UhulCode, s.CreatedAt, s.ExpiresAt, s.LockedAt != null || s.ExpiresAt <= now,
            (int)Math.Ceiling((s.ExpiresAt - now).TotalDays))).ToList();
    }

    /// <summary>Prodlouží demo o dané dny (od konce, nebo od dneška, když už skončilo), odemkne účet a znovu povolí upomínky.</summary>
    public async Task<DateTime?> ExtendAsync(Guid id, int days)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var auth = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var signup = await auth.DemoSignups.FirstOrDefaultAsync(s => s.Id == id);
        if (signup is null) return null;

        var now = DateTime.UtcNow;
        signup.ExpiresAt = (signup.ExpiresAt > now ? signup.ExpiresAt : now).AddDays(days);
        signup.LockedAt = null;
        signup.Reminder7SentAt = null;
        signup.Reminder1SentAt = null;
        if (await users.FindByIdAsync(signup.UserId) is { } user)
        {
            await users.SetLockoutEndDateAsync(user, null);
            await users.UpdateSecurityStampAsync(user);
        }
        await auth.SaveChangesAsync();
        return signup.ExpiresAt;
    }

    /// <summary>
    /// Vytvoří samostatnou SQLite databázi jen s touto honitbou (včetně všech dat). Vrací cestu k dočasnému souboru, který má volající po použití smazat.
    /// Slouží k převodu dema na ostrou verzi.
    /// </summary>
    public async Task<string?> ExportAsync(Guid id)
    {
        DemoSignup? signup;
        await using (var scope = _scopes.CreateAsyncScope())
            signup = await scope.ServiceProvider.GetRequiredService<AuthDbContext>().DemoSignups.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id);
        if (signup is null) return null;

        var path = Path.Combine(Path.GetTempPath(), "demo-export-" + Guid.NewGuid().ToString("N") + ".db");
        try
        {
            await using var db = await _factory.CreateDbContextAsync();
            // Cesta je naše (dočasný soubor s náhodným názvem), ne vstup uživatele.
            await db.Database.ExecuteSqlRawAsync("VACUUM INTO '" + path.Replace("'", "''") + "'");

            var tenanted = db.Model.GetEntityTypes()
                .Where(e => e.GetTableName() is { } t && t != "Tenants" && e.FindProperty("TenantId") is not null)
                .Select(e => (Table: e.GetTableName()!, Column: e.FindProperty("TenantId")!.GetColumnName()))
                .Distinct().ToList();
            // Vlastněné tabulky bez TenantId (např. účasti na akcích) se čistí podle rodiče.
            var children = db.Model.GetEntityTypes()
                .Where(e => e.GetTableName() is { } t && t != "Tenants" && e.FindProperty("TenantId") is null)
                .SelectMany(e => e.GetForeignKeys().Select(fk => (Table: e.GetTableName()!, Column: fk.Properties[0].GetColumnName(),
                    Parent: fk.PrincipalEntityType.GetTableName()!, Key: fk.PrincipalKey.Properties[0].GetColumnName())))
                .Where(x => x.Parent != "Tenants")
                .Distinct().ToList();

            var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
            await using (connection)
            {
                await connection.OpenAsync();
                foreach (var (table, column) in tenanted)
                {
                    await using var cmd = connection.CreateCommand();
                    cmd.CommandText = "DELETE FROM \"" + table + "\" WHERE \"" + column + "\" <> $id";
                    cmd.Parameters.AddWithValue("$id", signup.TenantId.ToString().ToUpperInvariant());
                    await cmd.ExecuteNonQueryAsync();
                }
                await using (var cmd = connection.CreateCommand())
                {
                    cmd.CommandText = "DELETE FROM \"Tenants\" WHERE \"Id\" <> $id";
                    cmd.Parameters.AddWithValue("$id", signup.TenantId.ToString().ToUpperInvariant());
                    await cmd.ExecuteNonQueryAsync();
                }
                foreach (var (table, column, parent, key) in children)
                {
                    await using var cmd = connection.CreateCommand();
                    cmd.CommandText = "DELETE FROM \"" + table + "\" WHERE \"" + column + "\" NOT IN (SELECT \"" + key + "\" FROM \"" + parent + "\")";
                    await cmd.ExecuteNonQueryAsync();
                }
            }
            return path;
        }
        catch
        {
            try { File.Delete(path); } catch (IOException) { }
            throw;
        }
    }

    public async Task<bool> DeleteAsync(Guid id)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var auth = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
        var signup = await auth.DemoSignups.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id);
        if (signup is null) return false;
        await PurgeAsync(signup);
        return true;
    }

    /// <summary>Smaže ukázkovou honitbu, účet i záznam o demu.</summary>
    public async Task PurgeAsync(DemoSignup signup)
    {
        await PurgeTenantAsync(signup.TenantId);
        await using var scope = _scopes.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var auth = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
        if (await users.FindByIdAsync(signup.UserId) is { } user) await users.DeleteAsync(user);
        await auth.DemoSignups.Where(s => s.Id == signup.Id).ExecuteDeleteAsync();
        _directory.Invalidate();
    }

    private async Task<string> UniqueNameAsync(string spolek)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var name = $"{spolek} (DEMO)";
        for (var i = 2; await db.Tenants.AnyAsync(t => t.Name == name); i++) name = $"{spolek} (DEMO {i})";
        return name;
    }

    // Tabulky s TenantId se čistí opakovaně, protože některé vazby nemají kaskádu a smazat jdou až po svých potomcích.
    private async Task PurgeTenantAsync(Guid tenantId)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var tables = db.Model.GetEntityTypes()
            .Where(e => e.GetTableName() is { } t && t != "Tenants" && e.FindProperty("TenantId") is not null)
            .Select(e => (Table: e.GetTableName()!, Column: e.FindProperty("TenantId")!.GetColumnName()))
            .Distinct()
            .ToList();

        var pending = tables;
        for (var pass = 0; pass < 10 && pending.Count > 0; pass++)
        {
            var failed = new List<(string Table, string Column)>();
            foreach (var (table, column) in pending)
            {
                // Názvy tabulek a sloupců pocházejí z modelu EF, ne ze vstupu uživatele.
                var sql = "DELETE FROM \"" + table + "\" WHERE \"" + column + "\" = {0}";
                try
                {
                    await db.Database.ExecuteSqlRawAsync(sql, tenantId);
                }
                catch (Exception ex) when (ex is Microsoft.Data.Sqlite.SqliteException or DbUpdateException)
                {
                    failed.Add((table, column));
                }
            }
            if (failed.Count == pending.Count) break;
            pending = failed;
        }

        await db.Database.ExecuteSqlRawAsync("DELETE FROM \"Tenants\" WHERE \"Id\" = {0}", tenantId);
    }

    private bool AllowIp(string? ip)
    {
        ip = string.IsNullOrWhiteSpace(ip) ? "?" : ip;
        var now = DateTime.UtcNow;
        var list = _byIp.GetOrAdd(ip, _ => new());
        lock (list)
        {
            list.RemoveAll(t => now - t >= IpWindow);
            if (list.Count >= _options.MaxPerIpPerDay) return false;
            list.Add(now);
        }
        foreach (var key in _byIp.Where(kv => kv.Value.Count == 0).Select(kv => kv.Key).ToList()) _byIp.TryRemove(key, out _);
        return true;
    }

    private static bool IsEmail(string email) =>
        email.Length <= 150 && MailAddress.TryCreate(email, out var a) && a.Address == email && email.Contains('.', StringComparison.Ordinal);
}

/// <summary>Hlídá životní cyklus dem: upomínky 7 dní a 1 den před koncem, zamčení po vypršení a smazání po odkladu.</summary>
public sealed class DemoCleanupWorker : BackgroundService
{
    private readonly DemoOptions _options;
    private readonly IServiceScopeFactory _scopes;
    private readonly IWelcomeMailer _mailer;
    private readonly DemoService _demo;
    private readonly ILogger<DemoCleanupWorker> _log;

    public DemoCleanupWorker(DemoOptions options, IServiceScopeFactory scopes, IWelcomeMailer mailer, DemoService demo, ILogger<DemoCleanupWorker> log)
    {
        _options = options;
        _scopes = scopes;
        _mailer = mailer;
        _demo = demo;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled) return;
        var interval = TimeSpan.FromSeconds(Math.Max(1, _options.CheckIntervalSeconds));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunOnceAsync();
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _log.LogError(ex, "Údržba dem selhala.");
            }
            try { await Task.Delay(interval, stoppingToken); }
            catch (OperationCanceledException) { return; }
        }
    }

    internal async Task RunOnceAsync()
    {
        await using var scope = _scopes.CreateAsyncScope();
        var auth = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var now = DateTime.UtcNow;
        var grace = TimeSpan.FromDays(_options.GraceDays);

        var purgeBefore = now - grace;
        var remind7 = now.AddDays(7);
        var remind1 = now.AddDays(1);

        foreach (var s in await auth.DemoSignups.Where(s => s.ExpiresAt <= purgeBefore).ToListAsync())
        {
            await _demo.PurgeAsync(s);
            _log.LogInformation("Demo {Tenant} smazáno.", s.TenantName);
        }

        foreach (var s in await auth.DemoSignups.Where(s => s.LockedAt == null && s.ExpiresAt <= now).ToListAsync())
        {
            if (await users.FindByIdAsync(s.UserId) is { } user)
            {
                await users.SetLockoutEnabledAsync(user, true);
                await users.SetLockoutEndDateAsync(user, DateTimeOffset.MaxValue);
                await users.UpdateSecurityStampAsync(user);
            }
            s.LockedAt = now;
            await auth.SaveChangesAsync();
            await NotifyAsync(s, "Demo OrdoHuberti skončilo",
                $"Dobrý den,{Environment.NewLine}{Environment.NewLine}vaše demo OrdoHuberti pro „{s.TenantName}“ skončilo a přihlášení je pozastaveno. " +
                $"Ukázková data budou za {_options.GraceDays} dní smazána. Pokud chcete OrdoHuberti používat naostro, ozvěte se nám a založíme vám vlastní honitbu.{Environment.NewLine}");
        }

        foreach (var s in await auth.DemoSignups.Where(s => s.LockedAt == null && s.Reminder7SentAt == null && s.ExpiresAt <= remind7).ToListAsync())
        {
            s.Reminder7SentAt = now;
            await auth.SaveChangesAsync();
            await NotifyAsync(s, "Demo OrdoHuberti skončí za týden",
                $"Dobrý den,{Environment.NewLine}{Environment.NewLine}vaše demo OrdoHuberti pro „{s.TenantName}“ skončí {s.ExpiresAt:d. M. yyyy}. " +
                $"Pokud chcete pokračovat s vlastními daty, ozvěte se nám.{Environment.NewLine}");
        }

        foreach (var s in await auth.DemoSignups.Where(s => s.LockedAt == null && s.Reminder1SentAt == null && s.ExpiresAt <= remind1).ToListAsync())
        {
            s.Reminder1SentAt = now;
            await auth.SaveChangesAsync();
            await NotifyAsync(s, "Demo OrdoHuberti skončí zítra",
                $"Dobrý den,{Environment.NewLine}{Environment.NewLine}vaše demo OrdoHuberti pro „{s.TenantName}“ skončí zítra. Po skončení se přihlášení pozastaví.{Environment.NewLine}");
        }
    }

    private async Task NotifyAsync(DemoSignup s, string subject, string body)
    {
        if (!_mailer.IsConfigured) return;
        var error = await _mailer.SendMessageAsync(s.Email, subject, body);
        if (error is not null) _log.LogWarning("Upozornění na demo se nepodařilo odeslat: {Error}", error);
    }
}
