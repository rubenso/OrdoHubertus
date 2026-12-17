using Microsoft.EntityFrameworkCore;
using OrdoHuberti.Shared.Models;
using OrdoHuberti.Shared.Services;

namespace OrdoHuberti.Data;

/// <summary>Zvěř obhospodařovaná lovem. Vybrané druhy jsou vlastněná tabulka, proto má vlastní ukládání.</summary>
internal sealed class EfManagedGameService : EfServiceBase, ICrudService<ManagedGame>
{
    public EfManagedGameService(IDbContextFactory<AppDbContext> f, ITenantContext t) : base(f, t) { }

    public async Task<IReadOnlyList<ManagedGame>> GetAllAsync()
    {
        var tid = Tenant.Current.Id;
        await using var db = await Factory.CreateDbContextAsync();
        return await db.ManagedGames.AsNoTracking().Where(x => x.TenantId == tid).ToListAsync();
    }

    public async Task AddAsync(ManagedGame item)
    {
        item.TenantId = TenantId;
        item.IsDeleted = false;
        await using var db = await Factory.CreateDbContextAsync();
        db.ManagedGames.Add(item);
        await db.SaveChangesAsync();
    }

    public async Task UpdateAsync(ManagedGame item)
    {
        var tid = TenantId;
        await using var db = await Factory.CreateDbContextAsync();
        var existing = await db.ManagedGames.Include(x => x.Species)
            .FirstOrDefaultAsync(x => x.Id == item.Id && x.TenantId == tid);
        if (existing is null) return;

        item.TenantId = tid;
        item.IsDeleted = false;
        db.Entry(existing).CurrentValues.SetValues(item);

        var wanted = item.Species.Select(s => s.GameSeasonId).ToHashSet();
        existing.Species.RemoveAll(s => !wanted.Contains(s.GameSeasonId));
        foreach (var id in wanted.Where(id => existing.Species.All(s => s.GameSeasonId != id)))
            existing.Species.Add(new ManagedGameSpecies { GameSeasonId = id });

        // Změna jen vlastněné kolekce nemění řádek záznamu, proto ho označíme ručně.
        db.MarkChanged(existing);
        await db.SaveChangesAsync();
    }

    public async Task RemoveAsync(Guid id)
    {
        var tid = TenantId;
        await using var db = await Factory.CreateDbContextAsync();
        var existing = await db.ManagedGames.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tid);
        if (existing is null) return;
        existing.IsDeleted = true;
        await db.SaveChangesAsync();
    }
}
