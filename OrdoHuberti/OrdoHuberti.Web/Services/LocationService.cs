using Microsoft.EntityFrameworkCore;
using OrdoHuberti.Data;
using OrdoHuberti.Shared.Models;
using OrdoHuberti.Shared.Services;

namespace OrdoHuberti.Web.Services;

/// <summary>Sdílení polohy z prohlížeče. Ukládá jen poslední polohu každého člena, historie se neuchovává.</summary>
public sealed class LocationService : ILocationService
{
    private readonly IDbContextFactory<AppDbContext> _factory;
    private readonly ITenantContext _tenant;

    public LocationService(IDbContextFactory<AppDbContext> factory, ITenantContext tenant)
    {
        _factory = factory;
        _tenant = tenant;
    }

    public async Task ShareAsync(Guid memberId, double latitude, double longitude, double accuracy)
    {
        if (!double.IsFinite(latitude) || Math.Abs(latitude) > 90 ||
            !double.IsFinite(longitude) || Math.Abs(longitude) > 180 ||
            !double.IsFinite(accuracy) || accuracy < 0)
            throw new ArgumentOutOfRangeException(nameof(latitude), "Poloha není platná.");

        var tid = _tenant.Current.Id;
        await using var db = await _factory.CreateDbContextAsync();
        if (!await db.Members.AnyAsync(m => m.Id == memberId && m.TenantId == tid))
            throw new KeyNotFoundException("Člen nebyl nalezen.");

        var row = await db.MemberLocations.FirstOrDefaultAsync(x => x.MemberId == memberId);
        if (row is null)
        {
            row = new MemberLocation { MemberId = memberId, TenantId = tid };
            db.MemberLocations.Add(row);
        }
        row.Latitude = latitude;
        row.Longitude = longitude;
        row.Accuracy = accuracy;
        row.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
    }

    public async Task StopAsync(Guid memberId)
    {
        var tid = _tenant.Current.Id;
        await using var db = await _factory.CreateDbContextAsync();
        await db.MemberLocations.Where(x => x.MemberId == memberId && x.TenantId == tid).ExecuteDeleteAsync();
    }

    public async Task<IReadOnlyList<SharedPosition>> GetActiveAsync()
    {
        var tid = _tenant.Current.Id;
        var since = DateTime.UtcNow - LiveLocation.StaleAfter;
        await using var db = await _factory.CreateDbContextAsync();
        return await (from l in db.MemberLocations.AsNoTracking()
                      join m in db.Members.AsNoTracking() on l.MemberId equals m.Id
                      where l.TenantId == tid && m.TenantId == tid && l.UpdatedAt >= since
                      orderby m.FullName
                      select new SharedPosition(l.MemberId, m.FullName, l.Latitude, l.Longitude, l.Accuracy, l.UpdatedAt))
            .ToListAsync();
    }
}
