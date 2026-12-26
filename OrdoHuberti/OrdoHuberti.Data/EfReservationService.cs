using Microsoft.EntityFrameworkCore;
using OrdoHuberti.Shared.Models;
using OrdoHuberti.Shared.Services;

namespace OrdoHuberti.Data;

/// <summary>Rezervace zařízení: stejné místo nesmí být ve stejný den a část dne zarezervované dvakrát.</summary>
internal sealed class EfReservationService : EfServiceBase, ICrudService<PointReservation>
{
    private readonly EfCrudService<PointReservation> _crud;

    public EfReservationService(IDbContextFactory<AppDbContext> f, ITenantContext t) : base(f, t) =>
        _crud = new EfCrudService<PointReservation>(f, t);

    public Task<IReadOnlyList<PointReservation>> GetAllAsync() => _crud.GetAllAsync();

    public async Task AddAsync(PointReservation item)
    {
        await EnsureFreeAsync(item);
        await _crud.AddAsync(item);
    }

    public async Task UpdateAsync(PointReservation item)
    {
        await EnsureFreeAsync(item);
        await _crud.UpdateAsync(item);
    }

    public Task RemoveAsync(Guid id) => _crud.RemoveAsync(id);

    private async Task EnsureFreeAsync(PointReservation item)
    {
        if (item.PointId == Guid.Empty) throw new InvalidOperationException("Vyberte zařízení.");
        var all = await _crud.GetAllAsync();
        if (all.Any(r => r.Id != item.Id && r.PointId == item.PointId && r.Date == item.Date && PointReservation.Overlaps(r.Part, item.Part)))
            throw new InvalidOperationException("Zařízení je v tomto termínu už zarezervované.");
    }
}
