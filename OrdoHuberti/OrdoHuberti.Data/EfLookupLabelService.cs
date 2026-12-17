using Microsoft.EntityFrameworkCore;
using OrdoHuberti.Shared.Models;
using OrdoHuberti.Shared.Services;

namespace OrdoHuberti.Data;

/// <summary>Přepsané názvy číselníků. Kódy jsou pevné, lze měnit jen názvy; po uložení se načtou znovu do Labels.</summary>
internal sealed class EfLookupLabelService : EfServiceBase, ICrudService<LookupLabel>
{
    private readonly EfCrudService<LookupLabel> _crud;

    public EfLookupLabelService(IDbContextFactory<AppDbContext> f, ITenantContext t) : base(f, t) =>
        _crud = new EfCrudService<LookupLabel>(f, t);

    public Task<IReadOnlyList<LookupLabel>> GetAllAsync() => _crud.GetAllAsync();

    public Task AddAsync(LookupLabel item) =>
        throw new InvalidOperationException("Položky číselníků nelze přidávat, jen přejmenovat.");

    public async Task UpdateAsync(LookupLabel item)
    {
        await _crud.UpdateAsync(item);
        await using var db = await Factory.CreateDbContextAsync();
        DatabaseSeeder.LoadLabelOverrides(db, TenantId);
    }

    public Task RemoveAsync(Guid id) =>
        throw new InvalidOperationException("Položky číselníků nelze mazat.");
}
