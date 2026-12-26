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

    public async Task<ShareOutcome> ShareAsync(Guid memberId, double latitude, double longitude, double accuracy)
    {
        if (!double.IsFinite(latitude) || Math.Abs(latitude) > 90 ||
            !double.IsFinite(longitude) || Math.Abs(longitude) > 180 ||
            !double.IsFinite(accuracy) || accuracy < 0)
            throw new ArgumentOutOfRangeException(nameof(latitude), "Poloha není platná.");

        var tid = _tenant.Current.Id;
        await using var db = await _factory.CreateDbContextAsync();
        if (!await db.Members.AnyAsync(m => m.Id == memberId && m.TenantId == tid))
            throw new KeyNotFoundException("Člen nebyl nalezen.");

        // Mimo zahájenou akci se sdílení samo vypne, když je člen dál za hranicí honitby.
        if (await ActiveSessionAsync(db, tid) is null)
        {
            var boundary = await db.Grounds.AsNoTracking().Where(g => g.TenantId == tid).OrderBy(g => g.Name)
                .Select(g => g.BoundaryGeoJson).FirstOrDefaultAsync();
            if (BoundaryGeometry.DistanceOutsideMeters(boundary, latitude, longitude) is { } away && away > LiveTracking.AutoOffMeters)
            {
                await db.MemberLocations.Where(x => x.MemberId == memberId && x.TenantId == tid).ExecuteDeleteAsync();
                return ShareOutcome.OutsideBoundary;
            }
        }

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
        return ShareOutcome.Shared;
    }

    private static double DistanceMeters(double lat1, double lon1, double lat2, double lon2) =>
        LiveTracking.DistanceMeters(lat1, lon1, lat2, lon2);

    private static async Task<HuntSession?> ActiveSessionAsync(AppDbContext db, Guid tid)
    {
        var oldest = DateTime.UtcNow - LiveTracking.SessionMaxAge;
        return await db.HuntSessions.AsNoTracking()
            .Where(s => s.TenantId == tid && s.EndedAt == null && s.StartedAt >= oldest)
            .OrderByDescending(s => s.StartedAt).FirstOrDefaultAsync();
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
        if (await ActiveSessionAsync(db, tid) is not null) return;
        await db.MemberLocations.Where(x => x.MemberId == memberId && x.TenantId == tid).ExecuteDeleteAsync();
    }

    public async Task<IReadOnlyList<MemberTrack>> GetTracksAsync(DateTime sinceUtc)
    {
        var tid = _tenant.Current.Id;
        var fresh = DateTime.UtcNow - LiveLocation.StaleAfter;
        await using var db = await _factory.CreateDbContextAsync();
        var members = await (from l in db.MemberLocations.AsNoTracking()
                             join m in db.Members.AsNoTracking() on l.MemberId equals m.Id
                             where l.TenantId == tid && m.TenantId == tid && l.UpdatedAt >= fresh
                             orderby m.FullName
                             select new { l.MemberId, m.FullName }).ToListAsync();
        if (members.Count == 0) return Array.Empty<MemberTrack>();
        var ids = members.Select(x => x.MemberId).ToList();
        var points = await db.LocationTrackPoints.AsNoTracking()
            .Where(x => x.TenantId == tid && ids.Contains(x.MemberId) && x.At >= sinceUtc)
            .OrderBy(x => x.At).Select(x => new { x.MemberId, x.Latitude, x.Longitude, x.At }).ToListAsync();
        var byMember = points.GroupBy(x => x.MemberId).ToDictionary(g => g.Key, g => g.TakeLast(600).ToList());
        return members
            .Select(m => new MemberTrack(m.MemberId, m.FullName, LiveTracking.ColorFor(m.MemberId),
                byMember.TryGetValue(m.MemberId, out var p) ? p.Select(x => new TrackPoint(x.Latitude, x.Longitude, x.At)).ToList() : new List<TrackPoint>()))
            .Where(t => t.Points.Count > 0)
            .ToList();
    }

    public async Task<HuntSessionInfo?> GetSessionAsync()
    {
        var tid = _tenant.Current.Id;
        await using var db = await _factory.CreateDbContextAsync();
        var s = await ActiveSessionAsync(db, tid);
        if (s is null) return null;
        var by = s.StartedByMemberId is { } id
            ? await db.Members.AsNoTracking().Where(m => m.Id == id && m.TenantId == tid).Select(m => m.FullName).FirstOrDefaultAsync()
            : null;
        return new HuntSessionInfo(s.Id, s.Title, by, s.StartedAt);
    }

    public async Task StartSessionAsync(Guid memberId, string title)
    {
        var tid = _tenant.Current.Id;
        await using var db = await _factory.CreateDbContextAsync();
        if (await ActiveSessionAsync(db, tid) is not null) return;
        if (!await db.Members.AnyAsync(m => m.Id == memberId && m.TenantId == tid))
            throw new KeyNotFoundException("Člen nebyl nalezen.");
        db.HuntSessions.Add(new HuntSession
        {
            TenantId = tid,
            StartedByMemberId = memberId,
            Title = string.IsNullOrWhiteSpace(title) ? "Akce" : title.Trim()[..Math.Min(200, title.Trim().Length)],
            StartedAt = DateTime.UtcNow,
        });
        await db.SaveChangesAsync();
    }

    public async Task EndSessionAsync()
    {
        var tid = _tenant.Current.Id;
        await using var db = await _factory.CreateDbContextAsync();
        await db.HuntSessions.Where(s => s.TenantId == tid && s.EndedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.EndedAt, DateTime.UtcNow));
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
