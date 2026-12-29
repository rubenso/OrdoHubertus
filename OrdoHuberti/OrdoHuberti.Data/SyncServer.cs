using Microsoft.EntityFrameworkCore;
using OrdoHuberti.Shared.Models;
using OrdoHuberti.Shared.Services;

namespace OrdoHuberti.Data;

/// <summary>Kdo synchronizaci provádí (z přihlášení).</summary>
public sealed record SyncCaller(MemberRole Role, Guid? MemberId);

/// <summary>
/// Serverová část synchronizace. Přijme změny ze zařízení (po kontrole oprávnění a verze)
/// a vrátí změny, které zařízení ještě nezná – jen to, co smí uživatel vidět.
/// </summary>
public sealed class SyncServer
{
    private static readonly TimeSpan MaxClockSkew = TimeSpan.FromMinutes(5);

    private readonly IDbContextFactory<AppDbContext> _factory;
    private readonly ITenantContext _tenantContext;

    public SyncServer(IDbContextFactory<AppDbContext> factory, ITenantContext tenantContext)
    {
        _factory = factory;
        _tenantContext = tenantContext;
    }

    public async Task<SyncResponse> SyncAsync(SyncRequest request, SyncCaller caller)
    {
        var tenant = _tenantContext.Current;
        if (tenant.Id == Guid.Empty) throw new InvalidOperationException("Na serveru není založen spolek.");

        await using var db = await _factory.CreateDbContextAsync();
        var rejected = new HashSet<Guid>();
        var applier = new Applier(db, tenant.Id, caller, rejected);
        await applier.ApplyAsync(request.Changes);

        var serverTime = DateTime.UtcNow;
        var changes = await CollectAsync(db, tenant.Id, caller, request.Since, rejected);
        return new SyncResponse
        {
            ServerTime = serverTime,
            Changes = changes,
            Rejected = rejected.Count,
            RejectedIds = rejected.ToList(),
        };
    }

    private static async Task<ChangeSet> CollectAsync(AppDbContext db, Guid tid, SyncCaller caller, DateTime? since, HashSet<Guid> rejected)
    {
        var set = new ChangeSet();
        var role = caller.Role;
        var rej = rejected.ToList();

        bool Wanted(TenantEntity e) => since is null ? !e.IsDeleted : (e.UpdatedAt > since || rej.Contains(e.Id));

        var tenant = await db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tid);
        if (tenant is not null && (since is null || tenant.UpdatedAt > since)) set.Tenant = tenant;

        var members = (await db.Members.AsNoTracking().IgnoreQueryFilters().Where(m => m.TenantId == tid).ToListAsync())
            .Where(Wanted).ToList();
        if (caller.MemberId is null) members.Clear();
        else if (!Policies.IsFullMember(role)) members = members.Where(m => m.Id == caller.MemberId).ToList();
        else if (!Policies.IsStaff(role))
            members = members.Select(m => m.Id == caller.MemberId ? m : new Member
            {
                Id = m.Id, TenantId = m.TenantId, FullName = m.FullName, TitleBefore = m.TitleBefore, TitleAfter = m.TitleAfter, Role = m.Role,
                UpdatedAt = m.UpdatedAt, IsDeleted = m.IsDeleted,
            }).ToList();
        set.Members = members;

        var events = (await db.Events.AsNoTracking().IgnoreQueryFilters().Include(e => e.Attendances)
            .Where(e => e.TenantId == tid).ToListAsync()).Where(Wanted).ToList();
        if (!Policies.IsFullMember(role))
            foreach (var e in events) e.Attendances = e.Attendances.Where(a => a.MemberId == caller.MemberId).ToList();
        set.Events = events;

        if (Policies.IsFullMember(role))
        {
            set.Grounds = (await db.Grounds.AsNoTracking().IgnoreQueryFilters().Where(x => x.TenantId == tid).ToListAsync()).Where(Wanted).ToList();
            set.PlanItems = (await db.PlanItems.AsNoTracking().IgnoreQueryFilters().Where(x => x.TenantId == tid).ToListAsync()).Where(Wanted).ToList();
            set.Records = (await db.Records.AsNoTracking().IgnoreQueryFilters().Where(x => x.TenantId == tid).ToListAsync()).Where(Wanted).ToList();
            set.Points = (await db.Points.AsNoTracking().IgnoreQueryFilters().Where(x => x.TenantId == tid).ToListAsync()).Where(Wanted).ToList();
            set.GameTags = (await db.GameTags.AsNoTracking().IgnoreQueryFilters().Where(x => x.TenantId == tid).ToListAsync()).Where(Wanted).ToList();
        }

        // Číselník zvěře potřebuje každý, kdo může nahlásit úlovek (host, honec, adept).
        set.GameSeasons = (await db.GameSeasons.AsNoTracking().IgnoreQueryFilters().Where(x => x.TenantId == tid).ToListAsync()).Where(Wanted).ToList();

        var reports = (await db.HarvestReports.AsNoTracking().IgnoreQueryFilters().Where(x => x.TenantId == tid).ToListAsync()).Where(Wanted);
        set.Reports = Policies.IsManage(role) ? reports.ToList() : reports.Where(r => caller.MemberId is not null && r.MemberId == caller.MemberId).ToList();

        return set;
    }

    private sealed class Applier
    {
        private readonly AppDbContext _db;
        private readonly Guid _tid;
        private readonly SyncCaller _caller;
        private readonly HashSet<Guid> _rejected;
        private readonly DateTime _now = DateTime.UtcNow;
        private HashSet<Guid> _memberIds = new();

        public Applier(AppDbContext db, Guid tid, SyncCaller caller, HashSet<Guid> rejected)
        {
            _db = db;
            _tid = tid;
            _caller = caller;
            _rejected = rejected;
        }

        private bool IsManage => Policies.IsManage(_caller.Role);
        private bool IsFullMember => Policies.IsFullMember(_caller.Role);

        public async Task ApplyAsync(ChangeSet c)
        {
            _memberIds = (await _db.Members.IgnoreQueryFilters().Where(m => m.TenantId == _tid).Select(m => m.Id).ToListAsync()).ToHashSet();

            await ApplyMembersAsync(c.Members);
            await ApplySimpleAsync(c.Grounds, _db.Grounds, _ => IsManage, (d, s) =>
            {
                d.Name = s.Name; d.Type = s.Type; d.Code = s.Code; d.AreaHa = s.AreaHa; d.Municipality = s.Municipality;
                                d.UhulCode = s.UhulCode; d.Region = s.Region; d.District = s.District; d.Note = s.Note;
                d.HolderType = s.HolderType; d.HolderName = s.HolderName; d.HolderAddress = s.HolderAddress; d.HolderIco = s.HolderIco; d.HolderContact = s.HolderContact;
                d.UserType = s.UserType; d.UserName = s.UserName; d.UserAddress = s.UserAddress; d.UserIco = s.UserIco; d.UserContact = s.UserContact;
                d.MapLatitude = s.MapLatitude; d.MapLongitude = s.MapLongitude; d.MapZoom = s.MapZoom; d.BoundaryGeoJson = s.BoundaryGeoJson;
            });
            await ApplyPlanAsync(c.PlanItems);
            await ApplySimpleAsync(c.Points, _db.Points, _ => IsManage, (d, s) =>
            {
                d.Name = s.Name; d.Type = s.Type; d.Latitude = s.Latitude; d.Longitude = s.Longitude; d.Note = s.Note;
            });
            await ApplyEventsAsync(c.Events);
            await ApplyRecordsAsync(c.Records);
            await ApplyReportsAsync(c.Reports);
            await _db.SaveChangesAsync();
        }

        private async Task<Dictionary<Guid, T>> LoadAsync<T>(IQueryable<T> set, IEnumerable<T> incoming) where T : TenantEntity
        {
            var ids = incoming.Select(i => i.Id).Distinct().ToList();
            if (ids.Count == 0) return new();
            return await set.IgnoreQueryFilters().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id);
        }

        private async Task ApplySimpleAsync<T>(List<T> incoming, DbSet<T> set, Func<T, bool> allowed, Action<T, T> copy) where T : TenantEntity
        {
            var existing = await LoadAsync(set, incoming);
            foreach (var inc in incoming)
            {
                existing.TryGetValue(inc.Id, out var cur);
                if (cur is not null && cur.TenantId != _tid || !allowed(inc)) { Reject(inc.Id); continue; }
                if (cur is null)
                {
                    inc.TenantId = _tid;
                    inc.UpdatedAt = _now;
                    set.Add(inc);
                    existing[inc.Id] = inc;
                }
                else if (cur.UpdatedAt <= inc.UpdatedAt)
                {
                    copy(cur, inc);
                    cur.IsDeleted = inc.IsDeleted;
                    cur.UpdatedAt = _now;
                }
                else Reject(inc.Id);
            }
            await _db.SaveChangesAsync();
        }

        private async Task ApplyMembersAsync(List<Member> incoming)
        {
            var existing = await LoadAsync(_db.Members, incoming);
            foreach (var inc in incoming)
            {
                existing.TryGetValue(inc.Id, out var cur);
                var allowed = IsManage
                    && (Policies.IsHospodar(_caller.Role) || (inc.Role != MemberRole.Admin && cur?.Role != MemberRole.Admin && cur?.IsAdmin != true))
                    && (cur is null || cur.TenantId == _tid);
                if (!allowed) { Reject(inc.Id); continue; }

                if (cur is null)
                {
                    inc.TenantId = _tid;
                    inc.IsAdmin = false;
                    inc.UpdatedAt = _now;
                    _db.Members.Add(inc);
                    existing[inc.Id] = inc;
                    _memberIds.Add(inc.Id);
                }
                else if (cur.UpdatedAt <= inc.UpdatedAt)
                {
                    cur.FullName = inc.FullName; cur.TitleBefore = inc.TitleBefore; cur.TitleAfter = inc.TitleAfter; cur.Email = inc.Email; cur.Phone = inc.Phone; cur.Role = inc.Role;
                    cur.FirearmLicenseValidTo = inc.FirearmLicenseValidTo; cur.HuntingTicketValidTo = inc.HuntingTicketValidTo;
                    cur.FirearmLicenseNumber = inc.FirearmLicenseNumber; cur.HuntingTicketNumber = inc.HuntingTicketNumber;
                    cur.FeePaid = inc.FeePaid; cur.BrigadeHours = inc.BrigadeHours; cur.Hunts = inc.Hunts;
                    cur.IsDeleted = inc.IsDeleted;
                    cur.UpdatedAt = _now;
                }
                else Reject(inc.Id);
            }
            await _db.SaveChangesAsync();
        }

        private async Task ApplyPlanAsync(List<HarvestPlanItem> incoming)
        {
            foreach (var inc in incoming)
            {
                if (!IsManage) { Reject(inc.Id); continue; }

                // Řádek plánu je určen klíčem (rok, zvěř); id jen pomáhá zařízením nevytvářet duplicity.
                var cur = await _db.PlanItems.IgnoreQueryFilters().FirstOrDefaultAsync(p =>
                    p.TenantId == _tid && p.Year == inc.Year && p.GameId == inc.GameId);
                if (cur is null)
                {
                    inc.TenantId = _tid;
                    inc.UpdatedAt = _now;
                    _db.PlanItems.Add(inc);
                }
                else if (cur.UpdatedAt <= inc.UpdatedAt)
                {
                    cur.PlannedCount = inc.PlannedCount;
                    cur.IsDeleted = inc.IsDeleted;
                    cur.UpdatedAt = _now;
                }
                else Reject(cur.Id);
                await _db.SaveChangesAsync();
            }
        }

        private async Task ApplyEventsAsync(List<HuntEvent> incoming)
        {
            var ids = incoming.Select(i => i.Id).Distinct().ToList();
            var existing = ids.Count == 0
                ? new Dictionary<Guid, HuntEvent>()
                : await _db.Events.IgnoreQueryFilters().Include(e => e.Attendances).Where(e => ids.Contains(e.Id)).ToDictionaryAsync(e => e.Id);

            foreach (var inc in incoming)
            {
                existing.TryGetValue(inc.Id, out var cur);
                if (cur is not null && cur.TenantId != _tid) { Reject(inc.Id); continue; }

                var changed = false;
                if (cur is null)
                {
                    if (!IsManage) { Reject(inc.Id); continue; }
                    cur = new HuntEvent { Id = inc.Id, TenantId = _tid };
                    CopyEventFields(cur, inc);
                    _db.Events.Add(cur);
                    existing[cur.Id] = cur;
                    changed = true;
                }
                else if (IsManage && cur.UpdatedAt <= inc.UpdatedAt)
                {
                    CopyEventFields(cur, inc);
                    changed = true;
                }

                // Účasti se slučují po jedné podle času změny, aby se nepřepsaly novější odpovědi ostatních.
                foreach (var a in inc.Attendances)
                {
                    if (!_memberIds.Contains(a.MemberId)) continue;
                    if (!IsManage && a.MemberId != _caller.MemberId) continue;

                    var stamp = a.UpdatedAt > _now + MaxClockSkew ? _now : a.UpdatedAt;
                    var att = cur.Attendances.FirstOrDefault(x => x.MemberId == a.MemberId);
                    if (att is null)
                    {
                        cur.Attendances.Add(new Attendance { MemberId = a.MemberId, Status = a.Status, UpdatedAt = stamp });
                        changed = true;
                    }
                    else if (stamp > att.UpdatedAt)
                    {
                        att.Status = a.Status;
                        att.UpdatedAt = stamp;
                        changed = true;
                    }
                }

                if (changed)
                {
                    _db.MarkChanged(cur);
                    cur.UpdatedAt = _now;
                }
            }
            await _db.SaveChangesAsync();
        }

        private static void CopyEventFields(HuntEvent d, HuntEvent s)
        {
            d.Title = s.Title; d.Type = s.Type; d.Start = s.Start; d.Location = s.Location;
            d.Capacity = s.Capacity; d.Note = s.Note; d.IsDeleted = s.IsDeleted;
        }

        private async Task ApplyRecordsAsync(List<HarvestRecord> incoming)
        {
            var existing = await LoadAsync(_db.Records, incoming);
            foreach (var inc in incoming)
            {
                existing.TryGetValue(inc.Id, out var cur);
                var allowed = (cur is null || cur.TenantId == _tid)
                    && (IsManage || (IsFullMember && _caller.MemberId is { } me && inc.MemberId == me && (cur is null || cur.MemberId == me)))
                    && (inc.MemberId is null || _memberIds.Contains(inc.MemberId.Value));
                if (!allowed) { Reject(inc.Id); continue; }

                if (cur is null)
                {
                    inc.TenantId = _tid;
                    inc.UpdatedAt = _now;
                    _db.Records.Add(inc);
                    existing[inc.Id] = inc;
                }
                else if (cur.UpdatedAt <= inc.UpdatedAt)
                {
                    cur.Date = inc.Date; cur.GameId = inc.GameId; cur.MemberId = inc.MemberId;
                    cur.WeightKg = inc.WeightKg; cur.Place = inc.Place; cur.Note = inc.Note;
                    cur.Latitude = inc.Latitude; cur.Longitude = inc.Longitude;
                    cur.TagNumber = inc.TagNumber; cur.CicPoints = inc.CicPoints; cur.Medal = inc.Medal;
                    cur.PricePerKg = inc.PricePerKg; cur.VetProtocolNumber = inc.VetProtocolNumber; cur.Inspector = inc.Inspector;
                    cur.AgeClass = inc.AgeClass; cur.Origin = inc.Origin;

                    cur.IsDeleted = inc.IsDeleted;
                    cur.UpdatedAt = _now;
                }
                else Reject(inc.Id);
            }
            await _db.SaveChangesAsync();
        }

        private async Task ApplyReportsAsync(List<HarvestReport> incoming)
        {
            var existing = await LoadAsync(_db.HarvestReports, incoming);
            foreach (var inc in incoming)
            {
                existing.TryGetValue(inc.Id, out var cur);
                var me = _caller.MemberId;

                // Nahlašovatel zakládá jen čekající hlášení na své jméno a do rozhodnutí je smí upravit nebo stáhnout; o stavu rozhoduje hospodář.
                var allowed = (cur is null || cur.TenantId == _tid)
                    && (inc.MemberId is null || _memberIds.Contains(inc.MemberId.Value))
                    && (IsManage || (me is not null && inc.MemberId == me
                        && inc.Status == HarvestReportStatus.Pending
                        && (cur is null || (cur.MemberId == me && cur.Status == HarvestReportStatus.Pending))));
                if (!allowed) { Reject(inc.Id); continue; }

                if (cur is null)
                {
                    inc.TenantId = _tid;
                    inc.UpdatedAt = _now;
                    _db.HarvestReports.Add(inc);
                    existing[inc.Id] = inc;
                }
                else if (cur.UpdatedAt <= inc.UpdatedAt)
                {
                    cur.Date = inc.Date; cur.GameId = inc.GameId; cur.MemberId = inc.MemberId;
                    cur.WeightKg = inc.WeightKg; cur.Place = inc.Place; cur.Note = inc.Note;
                    cur.Latitude = inc.Latitude; cur.Longitude = inc.Longitude;
                    cur.Status = inc.Status; cur.DecisionNote = inc.DecisionNote; cur.DecidedOn = inc.DecidedOn;
                    cur.HarvestRecordId = inc.HarvestRecordId;
                    cur.IsDeleted = inc.IsDeleted;
                    cur.UpdatedAt = _now;
                }
                else Reject(inc.Id);
            }
            await _db.SaveChangesAsync();
        }

        private void Reject(Guid id) => _rejected.Add(id);
    }
}
