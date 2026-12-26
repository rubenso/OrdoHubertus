using Microsoft.EntityFrameworkCore;
using OrdoHuberti.Shared.Models;
using OrdoHuberti.Shared.Services;

namespace OrdoHuberti.Data;

internal sealed class EfHarvestPhotoService : EfServiceBase, IHarvestPhotoService
{
    public EfHarvestPhotoService(IDbContextFactory<AppDbContext> f, ITenantContext t) : base(f, t) { }

    public async Task<IReadOnlyDictionary<Guid, int>> GetCountsAsync()
    {
        var tid = Tenant.Current.Id;
        await using var db = await Factory.CreateDbContextAsync();
        var ids = await db.HarvestPhotos.AsNoTracking().Where(p => p.TenantId == tid).Select(p => p.HarvestRecordId).ToListAsync();
        return ids.GroupBy(i => i).ToDictionary(g => g.Key, g => g.Count());
    }

    public async Task<IReadOnlyList<HarvestPhoto>> GetListAsync(Guid recordId)
    {
        var tid = Tenant.Current.Id;
        await using var db = await Factory.CreateDbContextAsync();
        return await db.HarvestPhotos.AsNoTracking()
            .Where(p => p.TenantId == tid && p.HarvestRecordId == recordId)
            .OrderBy(p => p.TakenAt)
            .Select(p => new HarvestPhoto
            {
                Id = p.Id, TenantId = p.TenantId, HarvestRecordId = p.HarvestRecordId, ContentType = p.ContentType,
                TakenAt = p.TakenAt, Latitude = p.Latitude, Longitude = p.Longitude, UpdatedAt = p.UpdatedAt,
            }).ToListAsync();
    }

    public async Task<byte[]?> GetDataAsync(Guid photoId)
    {
        var tid = Tenant.Current.Id;
        await using var db = await Factory.CreateDbContextAsync();
        return await db.HarvestPhotos.AsNoTracking().Where(p => p.TenantId == tid && p.Id == photoId).Select(p => p.Data).FirstOrDefaultAsync();
    }

    public async Task<Guid> AddAsync(Guid recordId, byte[] data, string contentType, DateTime takenAtUtc, double? latitude, double? longitude)
    {
        var tid = TenantId;
        if (data.Length == 0) throw new InvalidOperationException("Snímek je prázdný.");
        if (data.Length > HarvestPhoto.MaxBytes) throw new InvalidOperationException("Snímek je příliš velký (nejvýše 6 MB).");

        await using var db = await Factory.CreateDbContextAsync();
        if (!await db.Records.AnyAsync(r => r.Id == recordId && r.TenantId == tid)) throw new InvalidOperationException("Úlovek neexistuje.");
        if (await db.HarvestPhotos.CountAsync(p => p.TenantId == tid && p.HarvestRecordId == recordId) >= HarvestPhoto.MaxPerRecord)
            throw new InvalidOperationException($"K úlovku lze přiložit nejvýše {HarvestPhoto.MaxPerRecord} fotografií.");

        var photo = new HarvestPhoto
        {
            TenantId = tid, HarvestRecordId = recordId, Data = data, ContentType = contentType is { Length: > 0 } ? contentType : "image/jpeg",
            TakenAt = DateTime.SpecifyKind(takenAtUtc, DateTimeKind.Utc), Latitude = latitude, Longitude = longitude,
        };
        db.HarvestPhotos.Add(photo);
        await db.SaveChangesAsync();
        return photo.Id;
    }

    public async Task RemoveAsync(Guid photoId)
    {
        var tid = TenantId;
        await using var db = await Factory.CreateDbContextAsync();
        var p = await db.HarvestPhotos.FirstOrDefaultAsync(x => x.Id == photoId && x.TenantId == tid);
        if (p is null) return;
        p.IsDeleted = true;
        p.Data = Array.Empty<byte>();
        await db.SaveChangesAsync();
    }
}
