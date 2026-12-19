using Microsoft.EntityFrameworkCore;
using OrdoHuberti.Data;
using OrdoHuberti.Shared.Models;
using OrdoHuberti.Shared.Services;

namespace OrdoHuberti.Web.Services;

/// <summary>Sdílení polohy z prohlížeče. Ukládá poslední polohu každého člena a krátkou trasu (2 dny).</summary>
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

        // Do trasy se bod přidá jen po posunu nebo po delší době, aby tabulka nerostla zbytečně.
        var last = await db.LocationTrackPoints.AsNoTracking()
            .Where(x => x.TenantId == tid && x.MemberId == memberId)
            .OrderByDescending(x => x.At).FirstOrDefaultAsync();
        if (last is null || row.UpdatedAt - last.At > TimeSpan.FromMinutes(5) || DistanceMeters(last.Latitude, last.Longitude, latitude, longitude) > 15)
        {
            db.LocationTrackPoints.Add(new LocationTrackPoint { TenantId = tid, MemberId = memberId, Latitude = latitude, Longitude = longitude, At = row.UpdatedAt });
            var cutoff = row.UpdatedAt.AddDays(-2);
            await db.LocationTrackPoints.Where(x => x.TenantId == tid && x.MemberId == memberId && x.At < cutoff).ExecuteDeleteAsync();
        }
        await db.SaveChangesAsync();
    }

    private static double DistanceMeters(double lat1, double lon1, double lat2, double lon2)
    {
        const double R = 6371000;
        var dLat = (lat2 - lat1) * Math.PI / 180;
        var dLon = (lon2 - lon1) * Math.PI / 180;
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(lat1 * Math.PI / 180) * Math.Cos(lat2 * Math.PI / 180) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * R * Math.Asin(Math.Min(1, Math.Sqrt(a)));
    }

    public async Task<IReadOnlyList<TrackPoint>> GetTrackAsync(Guid memberId, DateTime sinceUtc)
    {
        var tid = _tenant.Current.Id;
        await using var db = await _factory.CreateDbContextAsync();
        var rows = await db.LocationTrackPoints.AsNoTracking()
            .Where(x => x.TenantId == tid && x.MemberId == memberId && x.At >= sinceUtc)
            .OrderBy(x => x.At).Select(x => new { x.Latitude, x.Longitude, x.At }).ToListAsync();
        return rows.Select(x => new TrackPoint(x.Latitude, x.Longitude, x.At)).ToList();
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
