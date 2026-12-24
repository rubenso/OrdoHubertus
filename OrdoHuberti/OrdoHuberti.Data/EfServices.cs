using Microsoft.EntityFrameworkCore;
using OrdoHuberti.Shared.Models;
using OrdoHuberti.Shared.Services;

namespace OrdoHuberti.Data;

internal abstract class EfServiceBase
{
    protected readonly IDbContextFactory<AppDbContext> Factory;
    protected readonly ITenantContext Tenant;

    protected EfServiceBase(IDbContextFactory<AppDbContext> factory, ITenantContext tenant)
    {
        Factory = factory;
        Tenant = tenant;
    }

    protected Guid TenantId
    {
        get
        {
            var id = Tenant.Current.Id;
            if (id == Guid.Empty) throw new InvalidOperationException("Zařízení zatím není spojeno se serverem.");
            return id;
        }
    }
}

internal sealed class EfMemberService : EfServiceBase, IMemberService
{
    public EfMemberService(IDbContextFactory<AppDbContext> f, ITenantContext t) : base(f, t) { }

    public async Task<IReadOnlyList<Member>> GetAllAsync()
    {
        var tid = Tenant.Current.Id;
        await using var db = await Factory.CreateDbContextAsync();
        return await db.Members.AsNoTracking().Where(m => m.TenantId == tid).OrderBy(m => m.FullName).ToListAsync();
    }

    public async Task AddAsync(Member member)
    {
        member.TenantId = TenantId;
        member.IsDeleted = false;
        member.IsAdmin = false;
        await using var db = await Factory.CreateDbContextAsync();
        db.Members.Add(member);
        await db.SaveChangesAsync();
    }

    public async Task UpdateAsync(Member member)
    {
        var tid = TenantId;
        if (string.IsNullOrWhiteSpace(member.FullName)) throw new ArgumentException("Jméno je povinné.");
        if (member.BrigadeHours < 0) throw new ArgumentException("Hodiny brigád nesmí být záporné.");
        await using var db = await Factory.CreateDbContextAsync();
        var m = await db.Members.FirstOrDefaultAsync(x => x.Id == member.Id && x.TenantId == tid);
        if (m is null) return;
        m.FullName = member.FullName.Trim();
        m.TitleBefore = Trim(member.TitleBefore);
        m.TitleAfter = Trim(member.TitleAfter);
        m.Email = string.IsNullOrWhiteSpace(member.Email) ? null : member.Email.Trim();
        m.Phone = string.IsNullOrWhiteSpace(member.Phone) ? null : member.Phone.Trim();
        m.FirearmLicenseNumber = Trim(member.FirearmLicenseNumber);
        m.FirearmLicenseValidTo = member.FirearmLicenseValidTo;
        m.HuntingTicketNumber = Trim(member.HuntingTicketNumber);
        m.HuntingTicketValidTo = member.HuntingTicketValidTo;
        m.FeePaid = member.FeePaid;
        m.BrigadeHours = member.BrigadeHours;
        m.Hunts = member.Hunts;
        await db.SaveChangesAsync();
    }

    private static string? Trim(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    public async Task SetRoleAsync(Guid id, MemberRole role)
    {
        var tid = TenantId;
        await using var db = await Factory.CreateDbContextAsync();
        var m = await db.Members.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tid);
        if (m is null || m.Role == role) return;
        m.Role = role;
        await db.SaveChangesAsync();
    }

    public async Task SetAdminAsync(Guid id, bool isAdmin)
    {
        var tid = TenantId;
        await using var db = await Factory.CreateDbContextAsync();
        var m = await db.Members.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tid);
        if (m is null || m.IsAdmin == isAdmin) return;
        m.IsAdmin = isAdmin;
        await db.SaveChangesAsync();
    }

    public async Task RemoveAsync(Guid id)
    {
        var tid = TenantId;
        await using var db = await Factory.CreateDbContextAsync();
        var m = await db.Members.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tid);
        if (m is null) return;
        m.IsDeleted = true;
        await db.SaveChangesAsync();
    }
}

internal sealed class EfEventService : EfServiceBase, IEventService
{
    public EfEventService(IDbContextFactory<AppDbContext> f, ITenantContext t) : base(f, t) { }

    public async Task<IReadOnlyList<HuntEvent>> GetAllAsync()
    {
        var tid = Tenant.Current.Id;
        await using var db = await Factory.CreateDbContextAsync();
        var activeMembers = (await db.Members.Where(m => m.TenantId == tid).Select(m => m.Id).ToListAsync()).ToHashSet();
        var events = await db.Events.AsNoTracking().Include(e => e.Attendances)
            .Where(e => e.TenantId == tid).OrderBy(e => e.Start).ToListAsync();
        foreach (var e in events)
            e.Attendances = e.Attendances.Where(a => activeMembers.Contains(a.MemberId)).ToList();
        return events;
    }

    public async Task AddAsync(HuntEvent item)
    {
        item.TenantId = TenantId;
        item.IsDeleted = false;
        await using var db = await Factory.CreateDbContextAsync();
        db.Events.Add(item);
        await db.SaveChangesAsync();
    }

    public async Task UpdateAsync(HuntEvent item)
    {
        var tid = TenantId;
        await using var db = await Factory.CreateDbContextAsync();
        var ev = await db.Events.FirstOrDefaultAsync(e => e.Id == item.Id && e.TenantId == tid);
        if (ev is null) return;
        ev.Title = item.Title.Trim();
        ev.Type = item.Type;
        ev.Start = item.Start;
        ev.Location = item.Location;
        ev.Capacity = item.Capacity;
        ev.Note = item.Note;
        await db.SaveChangesAsync();
    }

    public async Task RemoveAsync(Guid id)
    {
        var tid = TenantId;
        await using var db = await Factory.CreateDbContextAsync();
        var ev = await db.Events.FirstOrDefaultAsync(e => e.Id == id && e.TenantId == tid);
        if (ev is null) return;
        ev.IsDeleted = true;
        await db.SaveChangesAsync();
    }

    public async Task SetAttendanceAsync(Guid eventId, Guid memberId, AttendanceStatus status)
    {
        var tid = TenantId;
        await using var db = await Factory.CreateDbContextAsync();
        var ev = await db.Events.Include(e => e.Attendances).FirstOrDefaultAsync(e => e.Id == eventId && e.TenantId == tid);
        if (ev is null) return;
        if (!await db.Members.AnyAsync(m => m.Id == memberId && m.TenantId == tid)) return;

        var now = DateTime.UtcNow;
        var att = ev.Attendances.FirstOrDefault(a => a.MemberId == memberId);
        if (att is null) ev.Attendances.Add(new Attendance { MemberId = memberId, Status = status, UpdatedAt = now });
        else
        {
            att.Status = status;
            att.UpdatedAt = now;
        }

        db.MarkChanged(ev);
        await db.SaveChangesAsync();
    }
}

internal sealed class EfHarvestService : EfServiceBase, IHarvestService
{
    public EfHarvestService(IDbContextFactory<AppDbContext> f, ITenantContext t) : base(f, t) { }

    private static (DateOnly from, DateOnly to) YearRange(int year) => (new DateOnly(year, 1, 1), new DateOnly(year, 12, 31));

    public async Task<IReadOnlyList<HarvestRecord>> GetRecordsAsync(int year)
    {
        var tid = Tenant.Current.Id;
        var (from, to) = YearRange(year);
        await using var db = await Factory.CreateDbContextAsync();
        return await db.Records.AsNoTracking()
            .Where(r => r.TenantId == tid && r.Date >= from && r.Date <= to)
            .OrderByDescending(r => r.Date).ToListAsync();
    }

    public async Task<IReadOnlyList<PlanProgress>> GetPlanProgressAsync(int year)
    {
        var tid = Tenant.Current.Id;
        var (from, to) = YearRange(year);
        await using var db = await Factory.CreateDbContextAsync();
        var plan = await db.PlanItems.AsNoTracking().Where(p => p.TenantId == tid && p.Year == year).ToListAsync();
        var done = (await db.Records.AsNoTracking()
                .Where(r => r.TenantId == tid && r.Date >= from && r.Date <= to)
                .Select(r => r.GameId).ToListAsync())
            .GroupBy(g => g)
            .ToDictionary(g => g.Key, g => g.Count());
        var names = await db.GameSeasons.AsNoTracking().IgnoreQueryFilters()
            .Where(g => g.TenantId == tid).ToDictionaryAsync(g => g.Id);

        PlanProgress Row(Guid id, int planned, int count) =>
            new(id, names.TryGetValue(id, out var g) ? g.SpeciesName : "—", g?.CategoryText ?? "", planned, count);

        var rows = plan.Select(p => Row(p.GameId, p.PlannedCount, done.GetValueOrDefault(p.GameId)));
        var unplanned = done.Where(d => plan.All(p => p.GameId != d.Key)).Select(d => Row(d.Key, 0, d.Value));
        return rows.Concat(unplanned).OrderBy(r => r.Species).ThenBy(r => r.Category).ToList();
    }

    public async Task<IReadOnlyList<HarvestRecord>> GetTaggedRecordsAsync()
    {
        var tid = Tenant.Current.Id;
        await using var db = await Factory.CreateDbContextAsync();
        return await db.Records.AsNoTracking()
            .Where(r => r.TenantId == tid && r.TagNumber != null && r.TagNumber != "")
            .OrderByDescending(r => r.Date).ToListAsync();
    }

    private static async Task EnsureTagFreeAsync(AppDbContext db, Guid tenantId, HarvestRecord record)
    {
        record.TagNumber = string.IsNullOrWhiteSpace(record.TagNumber) ? null : record.TagNumber.Trim();
        if (record.TagNumber is not { } tag) return;
        var taken = await db.Records.AnyAsync(x => x.TenantId == tenantId && x.Id != record.Id && x.TagNumber == tag);
        if (taken) throw new InvalidOperationException($"Plomba č. {tag} je již použita u jiného úlovku.");
    }

    public async Task AddRecordAsync(HarvestRecord record)
    {
        record.TenantId = TenantId;
        record.IsDeleted = false;
        await using var db = await Factory.CreateDbContextAsync();
        await EnsureTagFreeAsync(db, record.TenantId, record);
        if (record.MemberId is { } mid && !await db.Members.AnyAsync(m => m.Id == mid && m.TenantId == record.TenantId))
            record.MemberId = null;
        db.Records.Add(record);
        await db.SaveChangesAsync();
    }

    public async Task UpdateRecordAsync(HarvestRecord record)
    {
        var tid = TenantId;
        await using var db = await Factory.CreateDbContextAsync();
        var r = await db.Records.FirstOrDefaultAsync(x => x.Id == record.Id && x.TenantId == tid);
        if (r is null) return;
        await EnsureTagFreeAsync(db, tid, record);
        r.Date = record.Date;
        r.GameId = record.GameId;
        r.WeightKg = record.WeightKg;
        r.Place = record.Place;
        r.Latitude = record.Latitude;
        r.Longitude = record.Longitude;
        r.Note = record.Note;
        r.TagNumber = record.TagNumber;
        r.CicPoints = record.CicPoints;
        r.Medal = record.Medal;
        r.PricePerKg = record.PricePerKg;
        r.VetProtocolNumber = record.VetProtocolNumber;
        r.Inspector = record.Inspector;
        r.AgeClass = record.AgeClass;
        r.Origin = record.Origin;
        if (record.MemberId is { } mid && await db.Members.AnyAsync(m => m.Id == mid && m.TenantId == tid))
            r.MemberId = mid;
        else if (record.MemberId is null)
            r.MemberId = null;
        await db.SaveChangesAsync();
    }

    public async Task RemoveRecordAsync(Guid id)
    {
        var tid = TenantId;
        await using var db = await Factory.CreateDbContextAsync();
        var r = await db.Records.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tid);
        if (r is null) return;
        r.IsDeleted = true;
        await db.SaveChangesAsync();
    }

    public async Task SetPlanAsync(int year, Guid gameId, int plannedCount)
    {
        var tid = TenantId;
        await using var db = await Factory.CreateDbContextAsync();
        var item = await db.PlanItems.IgnoreQueryFilters()
            .FirstOrDefaultAsync(p => p.TenantId == tid && p.Year == year && p.GameId == gameId);

        if (plannedCount <= 0)
        {
            if (item is null || item.IsDeleted) return;
            item.IsDeleted = true;
        }
        else if (item is null)
        {
            db.PlanItems.Add(new HarvestPlanItem
            {
                Id = HarvestPlanItem.CreateId(tid, year, gameId),
                TenantId = tid, Year = year, GameId = gameId, PlannedCount = plannedCount,
            });
        }
        else
        {
            item.IsDeleted = false;
            item.PlannedCount = plannedCount;
        }

        await db.SaveChangesAsync();
    }
}

internal sealed class EfGameCatalogService : EfServiceBase, IGameCatalogService
{
    public EfGameCatalogService(IDbContextFactory<AppDbContext> f, ITenantContext t) : base(f, t) { }

    public async Task<GameLookup> GetAsync()
    {
        var tid = Tenant.Current.Id;
        await using var db = await Factory.CreateDbContextAsync();
        var all = await db.GameSeasons.AsNoTracking().IgnoreQueryFilters().Where(g => g.TenantId == tid).ToListAsync();
        return new GameLookup(all);
    }
}

internal sealed class EfGroundService : EfServiceBase, IGroundService
{
    public EfGroundService(IDbContextFactory<AppDbContext> f, ITenantContext t) : base(f, t) { }

    public async Task<HuntingGround?> GetGroundAsync()
    {
        var tid = Tenant.Current.Id;
        await using var db = await Factory.CreateDbContextAsync();
        return await db.Grounds.AsNoTracking().Where(g => g.TenantId == tid).OrderBy(g => g.Name).FirstOrDefaultAsync();
    }

    public async Task<IReadOnlyList<PointOfInterest>> GetPointsAsync()
    {
        var tid = Tenant.Current.Id;
        await using var db = await Factory.CreateDbContextAsync();
        return await db.Points.AsNoTracking().Where(p => p.TenantId == tid).OrderBy(p => p.Name).ToListAsync();
    }

    public async Task AddPointAsync(PointOfInterest point)
    {
        point.TenantId = TenantId;
        point.IsDeleted = false;
        await using var db = await Factory.CreateDbContextAsync();
        db.Points.Add(point);
        await db.SaveChangesAsync();
    }

    public async Task UpdatePointAsync(PointOfInterest point)
    {
        var tid = TenantId;
        await using var db = await Factory.CreateDbContextAsync();
        var p = await db.Points.FirstOrDefaultAsync(x => x.Id == point.Id && x.TenantId == tid);
        if (p is null) return;
        p.Name = point.Name.Trim();
        p.Type = point.Type;
        p.Latitude = point.Latitude;
        p.Longitude = point.Longitude;
        p.Note = point.Note;
        await db.SaveChangesAsync();
    }

    public async Task RemovePointAsync(Guid id)
    {
        var tid = TenantId;
        await using var db = await Factory.CreateDbContextAsync();
        var p = await db.Points.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tid);
        if (p is null) return;
        p.IsDeleted = true;
        await db.SaveChangesAsync();
    }
}
