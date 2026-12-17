using Microsoft.EntityFrameworkCore;
using OrdoHuberti.Shared.Models;
using OrdoHuberti.Shared.Services;

namespace OrdoHuberti.Data;

/// <summary>Obecné ukládání záznamů spolku; použité pro všechny nové moduly.</summary>
internal sealed class EfCrudService<T> : EfServiceBase, ICrudService<T> where T : TenantEntity
{
    public EfCrudService(IDbContextFactory<AppDbContext> f, ITenantContext t) : base(f, t) { }

    public async Task<IReadOnlyList<T>> GetAllAsync()
    {
        var tid = Tenant.Current.Id;
        await using var db = await Factory.CreateDbContextAsync();
        return await db.Set<T>().AsNoTracking().Where(x => x.TenantId == tid).ToListAsync();
    }

    public async Task AddAsync(T item)
    {
        item.TenantId = TenantId;
        item.IsDeleted = false;
        await using var db = await Factory.CreateDbContextAsync();
        db.Set<T>().Add(item);
        await db.SaveChangesAsync();
    }

    public async Task UpdateAsync(T item)
    {
        var tid = TenantId;
        await using var db = await Factory.CreateDbContextAsync();
        var existing = await db.Set<T>().FirstOrDefaultAsync(x => x.Id == item.Id && x.TenantId == tid);
        if (existing is null) return;

        item.TenantId = tid;
        item.IsDeleted = false;
        db.Entry(existing).CurrentValues.SetValues(item);
        await db.SaveChangesAsync();
    }

    public async Task RemoveAsync(Guid id)
    {
        var tid = TenantId;
        await using var db = await Factory.CreateDbContextAsync();
        var existing = await db.Set<T>().FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tid);
        if (existing is null) return;
        existing.IsDeleted = true;
        await db.SaveChangesAsync();
    }
}
