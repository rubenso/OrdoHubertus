using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using OrdoHuberti.Control.Data;
using OrdoHuberti.Data;

namespace OrdoHuberti.Control.Services;

public sealed class ControlPaths(string root)
{
    public string Root { get; } = root;
    public string ControlDatabase => Path.Combine(Root, "control.db");
    public string InstancesRoot => Path.Combine(Root, "instances");
}

internal sealed class InstanceDbFactory(DbContextOptions<AppDbContext> options, OrdoDataOptions data) : IDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext() => new(options, data);
}

public sealed record CopyHonitbaRequest(Guid SourceInstanceId, Guid SourceHonitbaId, Guid TargetInstanceId, string NewName, bool IncludeData, bool AllowOverwrite);

public sealed class ProvisioningService(IDbContextFactory<ControlDbContext> controlFactory, ControlPaths paths)
{
    public static string MakeSlug(string name)
    {
        var folded = new string(name.Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());
        var slug = Regex.Replace(folded.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
        return slug.Length == 0 ? "instance" : slug.Length > 40 ? slug[..40].Trim('-') : slug;
    }

    public async Task WriteAuditAsync(string actor, string action, Guid? instanceId, string? detail = null)
    {
        await using var db = await controlFactory.CreateDbContextAsync();
        db.Audit.Add(new AuditEntry { Actor = actor, Action = action, InstanceId = instanceId, Detail = detail });
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Zaeviduje honitby, které už v existující databázi jsou, jako instanci založenou přes Control (zákazník, objednávka, instance, audit).
    /// Databázi nemění, jen ji čte. Opakované volání nic nezduplikuje.
    /// </summary>
    public async Task<Guid> RegisterExistingAsync(string databasePath, string customerName, string slug, IReadOnlyList<string> tenantNames, string actor)
    {
        if (!File.Exists(databasePath)) throw new FileNotFoundException("Databáze neexistuje.", databasePath);
        await using var control = await controlFactory.CreateDbContextAsync();
        var existing = await control.Instances.Where(i => i.Slug == slug).Select(i => i.Id).FirstOrDefaultAsync();
        if (existing != Guid.Empty) return existing;

        var efOptions = new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={databasePath};Mode=ReadOnly;Default Timeout=30").Options;
        await using var app = new AppDbContext(efOptions, new OrdoDataOptions { DatabasePath = databasePath });

        var customer = new Customer { Name = customerName };
        var order = new Order { CustomerId = customer.Id, Number = "EXISTUJICI-" + slug };
        var instance = new Instance
        {
            OrderId = order.Id, CustomerId = customer.Id, Slug = slug, Status = InstanceStatus.Active,
            DatabasePath = databasePath, ProvisionedAt = DateTime.UtcNow,
        };

        foreach (var name in tenantNames)
        {
            var tenant = await app.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Name == name);
            if (tenant is null) continue;
            var ground = await app.Grounds.AsNoTracking().Where(g => g.TenantId == tenant.Id).OrderBy(g => g.Name).FirstOrDefaultAsync();
            instance.Honitby.Add(new InstanceHonitba
            {
                Name = tenant.Name, UhulCode = ground?.UhulCode, AreaHa = ground?.AreaHa ?? 0m,
                Latitude = ground?.MapLatitude, Longitude = ground?.MapLongitude, TenantId = tenant.Id,
            });

            if (instance.HospodarName is null)
            {
                var manager = await app.Members.AsNoTracking().Where(m => m.TenantId == tenant.Id && m.Role == OrdoHuberti.Shared.Models.MemberRole.Manager && m.Email != null).FirstOrDefaultAsync();
                if (manager is not null) { instance.HospodarName = manager.FullName; instance.HospodarTitleBefore = manager.TitleBefore; instance.HospodarTitleAfter = manager.TitleAfter; instance.HospodarEmail = manager.Email; instance.HospodarPhone = manager.Phone; }
            }
        }
        if (instance.Honitby.Count == 0) throw new InvalidOperationException("V databázi nebyla nalezena žádná z honiteb.");

        control.Add(customer); control.Add(order); control.Add(instance);
        control.Audit.Add(new AuditEntry { Actor = actor, Action = "Zaregistrována existující instance", InstanceId = instance.Id, Detail = string.Join(", ", instance.Honitby.Select(h => h.Name)) });
        await control.SaveChangesAsync();
        return instance.Id;
    }

    /// <summary>
    /// Zkopíruje honitbu z jedné instance do jiné (i nově zadané): založí ji v cílové databázi a přenese profil, nastavení zvěře,
    /// číselníky a lhůty; volitelně i data nevázaná na osobu. Zdrojová databáze se jen čte. Honitbu, která už v cíli je, nepřepíše,
    /// pokud to není výslovně povoleno.
    /// </summary>
    public async Task<string> CopyHonitbaAsync(CopyHonitbaRequest request, string actor)
    {
        var newName = request.NewName.Trim();
        if (newName.Length == 0) throw new InvalidOperationException("Zadejte název nové honitby.");

        await using var control = await controlFactory.CreateDbContextAsync();
        var source = await control.Instances.Include(i => i.Honitby).FirstOrDefaultAsync(i => i.Id == request.SourceInstanceId)
            ?? throw new InvalidOperationException("Zdrojová instance neexistuje.");
        var sourceHonitba = source.Honitby.FirstOrDefault(h => h.Id == request.SourceHonitbaId)
            ?? throw new InvalidOperationException("Zdrojová honitba neexistuje.");
        if (source.DatabasePath is null || !File.Exists(source.DatabasePath) || sourceHonitba.TenantId is not { } sourceTenant)
            throw new InvalidOperationException("Zdrojová honitba není založena v databázi instance.");

        var target = await control.Instances.Include(i => i.Honitby).Include(i => i.Order).FirstOrDefaultAsync(i => i.Id == request.TargetInstanceId)
            ?? throw new InvalidOperationException("Cílová instance neexistuje.");
        if (target.Status == InstanceStatus.Suspended) throw new InvalidOperationException("Cílová instance je pozastavená.");
        if (target.Order?.Number.StartsWith("EXISTUJICI-") == true) throw new InvalidOperationException("Do zaregistrované existující instance se kopírovat nesmí.");
        if (target.Id == source.Id && string.Equals(sourceHonitba.Name, newName, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Honitbu nelze zkopírovat pod stejným názvem do téže instance.");

        var targetHonitba = target.Honitby.FirstOrDefault(h => string.Equals(h.Name, newName, StringComparison.OrdinalIgnoreCase));
        if (targetHonitba?.TenantId is not null && !request.AllowOverwrite)
            throw new InvalidOperationException("Honitba tohoto názvu už v cílové instanci existuje. Zvolte jiný název, nebo povolte přepsání nastavení.");
        if (targetHonitba is null)
        {
            control.InstanceHonitby.Add(new InstanceHonitba
            {
                InstanceId = target.Id, Name = newName, UhulCode = sourceHonitba.UhulCode, AreaHa = sourceHonitba.AreaHa,
                Latitude = sourceHonitba.Latitude, Longitude = sourceHonitba.Longitude,
            });
            await control.SaveChangesAsync();
        }

        await ProvisionAsync(target.Id, actor);
        var targetTenant = await control.InstanceHonitby.AsNoTracking().Where(h => h.InstanceId == target.Id && h.Name == newName).Select(h => h.TenantId).FirstOrDefaultAsync()
            ?? throw new InvalidOperationException("Honitbu se v cílové instanci nepodařilo založit.");

        var sourceOptions = new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={source.DatabasePath};Mode=ReadOnly;Default Timeout=30").Options;
        var targetOptions = new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={target.DatabasePath ?? Path.Combine(paths.InstancesRoot, target.Slug, "ordohuberti.db")};Default Timeout=30").Options;
        var result = await Task.Run(() =>
        {
            using var from = new AppDbContext(sourceOptions, new OrdoDataOptions { DatabasePath = source.DatabasePath });
            using var to = new AppDbContext(targetOptions, new OrdoDataOptions { CreateDefaultTenant = false, SeedDemoData = false });
            return HonitbaCopier.Copy(from, to, sourceTenant, targetTenant, request.IncludeData);
        });

        await WriteAuditAsync(actor, "Zkopírována honitba", target.Id,
            $"{source.Slug}/{sourceHonitba.Name} → {target.Slug}/{newName}; {result}{(request.IncludeData ? "; včetně dat" : "")}{(request.AllowOverwrite ? "; povoleno přepsání" : "")}");
        return result.ToString();
    }

    /// <summary>
    /// Založí databázi instance a v ní honitby z objednávky. Operace je opakovatelná: existující databáze se jen dorovná
    /// (honitba stejného názvu se znovu nezaloží).
    /// </summary>
    public async Task<string> ProvisionAsync(Guid instanceId, string actor)
    {
        await using var control = await controlFactory.CreateDbContextAsync();
        var instance = await control.Instances.Include(i => i.Honitby).Include(i => i.Customer).FirstOrDefaultAsync(i => i.Id == instanceId)
            ?? throw new InvalidOperationException("Instance neexistuje.");
        if (instance.Honitby.Count == 0) throw new InvalidOperationException("Instance nemá žádnou honitbu.");
        if (instance.Status == InstanceStatus.Suspended) throw new InvalidOperationException("Instance je pozastavená.");

        var dir = Path.Combine(paths.InstancesRoot, instance.Slug);
        Directory.CreateDirectory(dir);
        var dbPath = Path.Combine(dir, "ordohuberti.db");

        var dataOptions = new OrdoDataOptions { DatabasePath = dbPath, CreateDefaultTenant = false, SeedDemoData = false };
        var efOptions = new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={dbPath};Default Timeout=30").Options;
        var factory = new InstanceDbFactory(efOptions, dataOptions);

        // Honitby z katalogu: střed, zoom, hranice, kraj/okres/obec a držitel/uživatel (bez e-mailu a telefonu).
        var catalogIds = instance.Honitby.Where(h => h.CatalogEntryId is not null).Select(h => h.CatalogEntryId!.Value).ToList();
        var catalog = await control.Catalog.AsNoTracking().Where(e => catalogIds.Contains(e.Id)).ToDictionaryAsync(e => e.Id);
        var boundaries = await control.CatalogBoundaries.AsNoTracking().Where(b => catalogIds.Contains(b.EntryId)).ToDictionaryAsync(b => b.EntryId, b => b.GeoJson);

        await Task.Run(() =>
        {
            DatabaseSeeder.Initialize(factory, dataOptions);
            foreach (var h in instance.Honitby)
            {
                var request = new ProvisionRequest(
                    h.Name, instance.Customer?.Ico, null, h.UhulCode, h.AreaHa, h.Latitude, h.Longitude,
                    instance.HospodarName, instance.HospodarEmail, instance.HospodarPhone,
                    HospodarTitleBefore: instance.HospodarTitleBefore, HospodarTitleAfter: instance.HospodarTitleAfter);
                if (h.CatalogEntryId is { } cid && catalog.TryGetValue(cid, out var c))
                    request = CatalogActivation.ToRequest(request, c, boundaries.GetValueOrDefault(cid));
                h.TenantId = DatabaseSeeder.ProvisionTenant(factory, request);
            }
        });

        instance.DatabasePath = dbPath;
        instance.ProvisionedAt ??= DateTime.UtcNow;
        if (instance.Status == InstanceStatus.Draft) instance.Status = InstanceStatus.Trial;
        control.Audit.Add(new AuditEntry { Actor = actor, Action = "Založena instance", InstanceId = instance.Id, Detail = $"{instance.Honitby.Count} honitba(y), {dbPath}" });
        await control.SaveChangesAsync();
        return dbPath;
    }
}
