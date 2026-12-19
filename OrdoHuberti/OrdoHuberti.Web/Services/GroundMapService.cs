using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OrdoHuberti.Data;
using OrdoHuberti.Shared.Models;
using OrdoHuberti.Shared.Services;

namespace OrdoHuberti.Web.Services;

public sealed class GroundMapSettings
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public int? Zoom { get; set; }
    public string? BoundaryGeoJson { get; set; }
    public string? UhulCode { get; set; }
    public bool CanManage { get; set; }
    /// <summary>Úplný člen, který loví, může zapisovat úlovky a vidět členy a trasy; honec, adept a člen, který neloví, mapu jen prohlíží.</summary>
    public bool CanRecord { get; set; }
    /// <summary>Zprávy při honu vidí všichni úplní členové (i hospodář, který sám nelovi).</summary>
    public bool CanChat { get; set; }
}

public sealed class GroundMapService
{
    private readonly IDbContextFactory<AppDbContext> _factory;
    private readonly ITenantContext _tenant;

    public GroundMapService(IDbContextFactory<AppDbContext> factory, ITenantContext tenant)
    {
        _factory = factory;
        _tenant = tenant;
    }

    private async Task<MemberRole> GetRoleAsync(AppDbContext db, ClaimsPrincipal principal, bool readOnlyAllowed = false) =>
        (await GetMemberAsync(db, principal, readOnlyAllowed)).Role;

    private async Task<Member> GetMemberAsync(AppDbContext db, ClaimsPrincipal principal, bool readOnlyAllowed = false)
    {
        var tid = _tenant.Current.Id;
        if (tid == Guid.Empty || principal.Identity?.IsAuthenticated != true || principal.GetTenantId() != tid || principal.GetMemberId() is not { } memberId)
            throw new UnauthorizedAccessException();
        var member = await db.Members.AsNoTracking().SingleOrDefaultAsync(m => m.Id == memberId && m.TenantId == tid);
        if (member is null || !(readOnlyAllowed ? Policies.IsMapViewer(member.Role) : Policies.IsFullMember(member.Role))) throw new UnauthorizedAccessException();
        return member;
    }

    public async Task<GroundMapSettings?> GetAsync(ClaimsPrincipal principal)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var member = await GetMemberAsync(db, principal, readOnlyAllowed: true);
        var role = member.Role;
        var ground = await db.Grounds.AsNoTracking().Where(g => g.TenantId == _tenant.Current.Id).OrderBy(g => g.Name).FirstOrDefaultAsync();
        return ground is null ? null : new GroundMapSettings
        {
            Id = ground.Id, Name = ground.Name, Latitude = ground.MapLatitude, Longitude = ground.MapLongitude,
            Zoom = ground.MapZoom, BoundaryGeoJson = ground.BoundaryGeoJson, UhulCode = ground.UhulCode, CanManage = Policies.IsManage(role), CanRecord = Policies.IsFullMember(role) && member.Hunts, CanChat = Policies.IsFullMember(role)
        };
    }

    public async Task SaveAsync(ClaimsPrincipal principal, GroundMapSettings settings)
    {
        await using var db = await _factory.CreateDbContextAsync();
        if (!Policies.IsManage(await GetRoleAsync(db, principal))) throw new UnauthorizedAccessException();
        var ground = await db.Grounds.SingleOrDefaultAsync(g => g.Id == settings.Id && g.TenantId == _tenant.Current.Id)
            ?? throw new KeyNotFoundException("Honitba nebyla nalezena.");
        Validate(settings);
        ground.MapLatitude = settings.Latitude;
        ground.MapLongitude = settings.Longitude;
        ground.MapZoom = settings.Zoom;
        ground.BoundaryGeoJson = string.IsNullOrWhiteSpace(settings.BoundaryGeoJson) ? null : settings.BoundaryGeoJson.Trim();
        await db.SaveChangesAsync();
    }

    private static void Validate(GroundMapSettings settings)
    {
        if (settings.Latitude is not { } lat || !double.IsFinite(lat) || Math.Abs(lat) > 85.05112878 ||
            settings.Longitude is not { } lon || !double.IsFinite(lon) || Math.Abs(lon) > 180 ||
            settings.Zoom is not { } zoom || zoom < 2 || zoom > 19)
            throw new ValidationException("Nastavte platný střed a přiblížení mapy.");
        var json = settings.BoundaryGeoJson;
        if (string.IsNullOrWhiteSpace(json)) return;
        if (json.Length > 250000) throw new ValidationException("Hranice je příliš rozsáhlá.");
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String || type.GetString() != "Polygon" ||
                !root.TryGetProperty("coordinates", out var rings) || rings.ValueKind != JsonValueKind.Array || rings.GetArrayLength() is < 1 or > 20)
                throw new ValidationException("Hranice musí být GeoJSON Polygon s vnějším obrysem a nejvýše 19 výřezy (obora, enkláva).");
            foreach (var ring in rings.EnumerateArray())
            {
                if (ring.ValueKind != JsonValueKind.Array || ring.GetArrayLength() < 4 || ring.GetArrayLength() > 10001)
                    throw new ValidationException("Každý obrys musí mít 3 až 10 000 vrcholů a být uzavřený.");
                var points = new List<(double Lon, double Lat)>();
                foreach (var point in ring.EnumerateArray())
                {
                    if (point.ValueKind != JsonValueKind.Array || point.GetArrayLength() != 2 ||
                        point[0].ValueKind != JsonValueKind.Number || !point[0].TryGetDouble(out var x) || !double.IsFinite(x) || Math.Abs(x) > 180 ||
                        point[1].ValueKind != JsonValueKind.Number || !point[1].TryGetDouble(out var y) || !double.IsFinite(y) || Math.Abs(y) > 85.05112878)
                        throw new ValidationException("Hranice obsahuje neplatné souřadnice.");
                    points.Add((x, y));
                }
                if (points[0] != points[^1] || points.Take(points.Count - 1).Distinct().Count() < 3)
                    throw new ValidationException("Každý obrys musí být uzavřený a mít alespoň tři různé vrcholy.");
            }
        }
        catch (JsonException)
        {
            throw new ValidationException("Hranice není platný GeoJSON.");
        }
    }
}
