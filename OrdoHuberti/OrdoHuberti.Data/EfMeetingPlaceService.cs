using Microsoft.EntityFrameworkCore;
using OrdoHuberti.Shared.Models;
using OrdoHuberti.Shared.Services;

namespace OrdoHuberti.Data;

/// <summary>Číselník Místa srazu: názvy se nesmějí opakovat a výchozí je nejvýše jedno místo.</summary>
internal sealed class EfMeetingPlaceService : EfServiceBase, ICrudService<MeetingPlace>
{
    private readonly EfCrudService<MeetingPlace> _crud;

    public EfMeetingPlaceService(IDbContextFactory<AppDbContext> f, ITenantContext t) : base(f, t) =>
        _crud = new EfCrudService<MeetingPlace>(f, t);

    public Task<IReadOnlyList<MeetingPlace>> GetAllAsync() => _crud.GetAllAsync();

    public async Task AddAsync(MeetingPlace item)
    {
        item.Name = item.Name.Trim();
        await EnsureUniqueAsync(item);
        await _crud.AddAsync(item);
        await KeepSingleDefaultAsync(item);
    }

    public async Task UpdateAsync(MeetingPlace item)
    {
        item.Name = item.Name.Trim();
        await EnsureUniqueAsync(item);
        await _crud.UpdateAsync(item);
        await KeepSingleDefaultAsync(item);
    }

    public Task RemoveAsync(Guid id) => _crud.RemoveAsync(id);

    private async Task EnsureUniqueAsync(MeetingPlace item)
    {
        var all = await _crud.GetAllAsync();
        if (all.Any(p => p.Id != item.Id && string.Equals(p.Name, item.Name, StringComparison.CurrentCultureIgnoreCase)))
            throw new InvalidOperationException("Takové místo srazu už existuje.");
    }

    private async Task KeepSingleDefaultAsync(MeetingPlace saved)
    {
        if (!saved.IsDefault) return;
        var tid = TenantId;
        await using var db = await Factory.CreateDbContextAsync();
        var others = await db.Set<MeetingPlace>().Where(x => x.TenantId == tid && x.Id != saved.Id && x.IsDefault).ToListAsync();
        if (others.Count == 0) return;
        foreach (var o in others) o.IsDefault = false;
        await db.SaveChangesAsync();
    }
}
