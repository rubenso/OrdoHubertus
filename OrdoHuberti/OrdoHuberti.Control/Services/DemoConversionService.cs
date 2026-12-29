using Microsoft.EntityFrameworkCore;
using OrdoHuberti.Control.Data;
using OrdoHuberti.Data;

namespace OrdoHuberti.Control.Services;

/// <summary>
/// Převede demo na zákaznickou instanci: stáhne z dema samostatnou databázi honitby (včetně dat, která zájemce zadal),
/// uloží ji jako databázi nové instance a zaeviduje zákazníka, objednávku a instanci. Demo se nemaže.
/// </summary>
public sealed class DemoConversionService(DemoAdminService demos, ProvisioningService provisioning, IDbContextFactory<ControlDbContext> controlFactory, ControlPaths paths)
{
    private const string Suffix = " (DEMO";

    public async Task<Guid> ConvertAsync(Guid demoId, string actor)
    {
        var demo = (await demos.ListAsync()).FirstOrDefault(d => d.Id == demoId)
            ?? throw new InvalidOperationException("Demo neexistuje.");
        var name = PlainName(demo.TenantName);

        var slug = ProvisioningService.MakeSlug(name);
        await using (var control = await controlFactory.CreateDbContextAsync())
        {
            var baseSlug = slug;
            for (var i = 2; await control.Instances.AnyAsync(x => x.Slug == slug); i++) slug = $"{baseSlug}-{i}";
        }

        var dir = Path.Combine(paths.InstancesRoot, slug);
        Directory.CreateDirectory(dir);
        var dbPath = Path.Combine(dir, "ordohuberti.db");
        var download = dbPath + ".download";
        try
        {
            await demos.DownloadExportAsync(demoId, download);
            File.Move(download, dbPath, overwrite: true);

            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={dbPath};Pooling=False;Default Timeout=30").Options;
            await using (var db = new AppDbContext(options, new OrdoDataOptions { DatabasePath = dbPath, CreateDefaultTenant = false, SeedDemoData = false }))
            {
                if (await db.Tenants.CountAsync() != 1) throw new InvalidOperationException("Export dema neobsahuje právě jednu honitbu.");
                await db.Tenants.ExecuteUpdateAsync(s => s.SetProperty(t => t.Name, name));
            }

            var instanceId = await provisioning.RegisterExistingAsync(dbPath, name, slug, [name], actor);

            await using var control = await controlFactory.CreateDbContextAsync();
            var instance = await control.Instances.Include(i => i.Order).FirstAsync(i => i.Id == instanceId);
            // Číslo objednávky není EXISTUJICI-…, takže se do instance dají kopírovat honitby; stav je zkušební do zaplacení.
            if (instance.Order is not null) instance.Order.Number = "DEMO-" + slug;
            instance.Status = InstanceStatus.Trial;
            await control.SaveChangesAsync();

            await provisioning.WriteAuditAsync(actor, "Demo převedeno na instanci", instanceId, $"{demo.TenantName} ({demo.Email}) → {slug}");
            return instanceId;
        }
        catch
        {
            foreach (var file in new[] { download, dbPath })
            {
                try { File.Delete(file); } catch (IOException) { }
            }
            try { if (!Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir); } catch (IOException) { }
            throw;
        }
    }

    /// <summary>Název spolku bez přípony „(DEMO)“ nebo „(DEMO 2)“.</summary>
    internal static string PlainName(string tenantName)
    {
        var i = tenantName.LastIndexOf(Suffix, StringComparison.Ordinal);
        return (i > 0 ? tenantName[..i] : tenantName).Trim();
    }
}
