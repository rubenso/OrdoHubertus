using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OrdoHuberti.Shared.Models;

namespace OrdoHuberti.Data;

/// <summary>Co se odeslalo na server (otisky řádků), aby se po odpovědi poznalo, co se mezitím změnilo.</summary>
public sealed class SentSnapshot
{
    public Dictionary<Guid, string> Fingerprints { get; } = new();
}

/// <summary>Zařízení se spolkem, ke kterému patří, se změnil – místní data je potřeba smazat.</summary>
public sealed class TenantChangedException : Exception
{
    public TenantChangedException() : base("Server patří jinému spolku než data v zařízení.") { }
}

/// <summary>Zařízení: příprava odesílaných změn a zapsání odpovědi serveru do místní databáze.</summary>
public sealed class LocalSyncStore
{
    private const string LastServerTimeKey = "LastServerTime";

    // Značka, že zařízení už stáhlo plomby a nahlášení úlovků; starší instalace jednou stáhnou vše znovu.
    private const string TagsPulledKey = "GameTagsReportsPulled";
    private static readonly TimeSpan Overlap = TimeSpan.FromSeconds(10);

    private readonly IDbContextFactory<AppDbContext> _factory;
    private readonly DbTenantContext _tenant;

    public LocalSyncStore(IDbContextFactory<AppDbContext> factory, DbTenantContext tenant)
    {
        _factory = factory;
        _tenant = tenant;
    }

    public async Task<DateTime?> GetLastServerTimeAsync()
    {
        await using var db = await _factory.CreateDbContextAsync();
        var s = await db.SyncState.AsNoTracking().FirstOrDefaultAsync(x => x.Key == LastServerTimeKey);
        return s is not null && DateTime.TryParse(s.Value, null, System.Globalization.DateTimeStyles.RoundtripKind, out var t)
            ? DateTime.SpecifyKind(t, DateTimeKind.Utc) : null;
    }

    private static async Task SetLastServerTimeAsync(AppDbContext db, DateTime? value)
    {
        var s = await db.SyncState.FirstOrDefaultAsync(x => x.Key == LastServerTimeKey);
        if (value is null)
        {
            if (s is not null) db.SyncState.Remove(s);
        }
        else if (s is null) db.SyncState.Add(new SyncStateEntry { Key = LastServerTimeKey, Value = value.Value.ToString("O") });
        else s.Value = value.Value.ToString("O");
        await db.SaveChangesAsync();
    }

    /// <summary>Další synchronizace stáhne vše znovu (po přihlášení, aby se projevila změna oprávnění).</summary>
    public async Task ResetAsync()
    {
        await using var db = await _factory.CreateDbContextAsync();
        db.TrackChanges = false;
        await SetLastServerTimeAsync(db, null);
    }

    /// <summary>Smaže místní data, pokud patří jinému spolku než server.</summary>
    public async Task EnsureTenantAsync(Guid tenantId)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var local = await db.Tenants.AsNoTracking().Select(t => t.Id).ToListAsync();
        if (local.Count > 0 && (local.Count > 1 || local[0] != tenantId)) await WipeCoreAsync(db);
        _tenant.Refresh();
    }

    public async Task WipeAsync()
    {
        await using var db = await _factory.CreateDbContextAsync();
        await WipeCoreAsync(db);
        _tenant.Refresh();
    }

    private static async Task WipeCoreAsync(AppDbContext db)
    {
        await db.Database.ExecuteSqlRawAsync("DELETE FROM EventAttendances");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM Events");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM HarvestPhotos");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM Records");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM PlanItems");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM HarvestReports");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM GameTags");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM GameSeasons");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM Points");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM Grounds");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM Members");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM Tenants");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM SyncState");
    }

    /// <summary>Fotografie čekající na odeslání (nové) nebo na smazání na serveru. Běžná synchronizace je neposílá, nahrávají se zvlášť.</summary>
    public async Task<IReadOnlyList<HarvestPhoto>> GetPendingPhotosAsync()
    {
        await using var db = await _factory.CreateDbContextAsync();
        return await Dirty(db.HarvestPhotos).OrderBy(p => p.TakenAt).ToListAsync();
    }

    /// <summary>Fotografie je na serveru (nebo na něm byla smazána): přestane být „neodeslaná“, smazaná se odstraní úplně.</summary>
    public async Task CompletePhotoAsync(Guid photoId)
    {
        await using var db = await _factory.CreateDbContextAsync();
        db.TrackChanges = false;
        var p = await db.HarvestPhotos.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == photoId);
        if (p is null) return;
        if (p.IsDeleted) db.HarvestPhotos.Remove(p);
        else db.Entry(p).Property<bool>("IsDirty").CurrentValue = false;
        await db.SaveChangesAsync();
    }

    public async Task<(SyncRequest Request, SentSnapshot Snapshot)> BuildRequestAsync()
    {
        await using var db = await _factory.CreateDbContextAsync();
        var last = await db.Tenants.AnyAsync() && await db.SyncState.AnyAsync(x => x.Key == TagsPulledKey) ? await GetLastServerTimeAsync() : null;
        var snap = new SentSnapshot();
        var req = new SyncRequest { Since = last is null ? null : last.Value - Overlap };
        var c = req.Changes;

        c.Members = await Dirty(db.Members).ToListAsync();
        c.Grounds = await Dirty(db.Grounds).ToListAsync();
        c.PlanItems = await Dirty(db.PlanItems).ToListAsync();
        c.Points = await Dirty(db.Points).ToListAsync();
        c.Events = await Dirty(db.Events).Include(e => e.Attendances).ToListAsync();
        c.Records = await Dirty(db.Records).ToListAsync();
        c.Reports = await Dirty(db.HarvestReports).ToListAsync();

        foreach (var e in c.Members) snap.Fingerprints[e.Id] = Fingerprint(e);
        foreach (var e in c.Grounds) snap.Fingerprints[e.Id] = Fingerprint(e);
        foreach (var e in c.PlanItems) snap.Fingerprints[e.Id] = Fingerprint(e);
        foreach (var e in c.Points) snap.Fingerprints[e.Id] = Fingerprint(e);
        foreach (var e in c.Events) snap.Fingerprints[e.Id] = Fingerprint(e);
        foreach (var e in c.Records) snap.Fingerprints[e.Id] = Fingerprint(e);
        foreach (var e in c.Reports) snap.Fingerprints[e.Id] = Fingerprint(e);
        return (req, snap);
    }

    private static IQueryable<T> Dirty<T>(DbSet<T> set) where T : TenantEntity =>
        set.AsNoTracking().IgnoreQueryFilters().Where(x => EF.Property<bool>(x, "IsDirty"));

    private static string Fingerprint(TenantEntity e)
    {
        if (e is HuntEvent ev)
        {
            var copy = new HuntEvent
            {
                Id = ev.Id, TenantId = ev.TenantId, UpdatedAt = ev.UpdatedAt, IsDeleted = ev.IsDeleted, Title = ev.Title,
                Type = ev.Type, Start = ev.Start, Location = ev.Location, Capacity = ev.Capacity, Note = ev.Note,
                Attendances = ev.Attendances.OrderBy(a => a.MemberId).ToList(),
            };
            return JsonSerializer.Serialize(copy);
        }
        return JsonSerializer.Serialize(e, e.GetType());
    }

    /// <summary>Zapíše odpověď serveru. Vrací počet přijatých řádků.</summary>
    public async Task<int> ApplyAsync(SyncResponse resp, SentSnapshot snapshot)
    {
        await using var db = await _factory.CreateDbContextAsync();
        db.TrackChanges = false;
        var applier = new Applier(db, snapshot);
        var received = await applier.ApplyAsync(resp);
        await SetLastServerTimeAsync(db, resp.ServerTime);
        if (!await db.SyncState.AnyAsync(x => x.Key == TagsPulledKey))
        {
            db.SyncState.Add(new SyncStateEntry { Key = TagsPulledKey, Value = "1" });
            await db.SaveChangesAsync();
        }
        _tenant.Refresh();
        return received;
    }

    private sealed class Applier
    {
        private readonly AppDbContext _db;
        private readonly SentSnapshot _snap;
        private HashSet<Guid> _memberIds = new();

        public Applier(AppDbContext db, SentSnapshot snap)
        {
            _db = db;
            _snap = snap;
        }

        private bool IsDirty(TenantEntity e) => _db.Entry(e).Property<bool>("IsDirty").CurrentValue;
        private void SetDirty(TenantEntity e, bool v) => _db.Entry(e).Property<bool>("IsDirty").CurrentValue = v;

        /// <summary>Lokální řádek se smí přepsat serverem, pokud není neodeslaně změněn.</summary>
        private bool Overwritable(TenantEntity local) =>
            !IsDirty(local) || (_snap.Fingerprints.TryGetValue(local.Id, out var fp) && fp == Fingerprint(local));

        public async Task<int> ApplyAsync(SyncResponse resp)
        {
            var c = resp.Changes;
            var received = c.Count;

            if (c.Tenant is not null)
            {
                var local = await _db.Tenants.FirstOrDefaultAsync();
                if (local is null) _db.Tenants.Add(new Tenant { Id = c.Tenant.Id, Name = c.Tenant.Name, Ico = c.Tenant.Ico, UpdatedAt = c.Tenant.UpdatedAt });
                else if (local.Id != c.Tenant.Id) throw new TenantChangedException();
                else { local.Name = c.Tenant.Name; local.Ico = c.Tenant.Ico; local.UpdatedAt = c.Tenant.UpdatedAt; }
                await _db.SaveChangesAsync();
            }

            await ApplySimpleAsync(c.Members, _db.Members, (d, s) =>
            {
                d.FullName = s.FullName; d.TitleBefore = s.TitleBefore; d.TitleAfter = s.TitleAfter; d.Email = s.Email; d.Phone = s.Phone; d.Role = s.Role;
                d.FirearmLicenseValidTo = s.FirearmLicenseValidTo; d.HuntingTicketValidTo = s.HuntingTicketValidTo;
                d.FirearmLicenseNumber = s.FirearmLicenseNumber; d.HuntingTicketNumber = s.HuntingTicketNumber;
                d.FeePaid = s.FeePaid; d.BrigadeHours = s.BrigadeHours; d.IsAdmin = s.IsAdmin; d.Hunts = s.Hunts;
            });
            _memberIds = (await _db.Members.IgnoreQueryFilters().Select(m => m.Id).ToListAsync()).ToHashSet();

            await ApplySimpleAsync(c.Grounds, _db.Grounds, (d, s) =>
            {
                d.Name = s.Name; d.Type = s.Type; d.Code = s.Code; d.AreaHa = s.AreaHa; d.Municipality = s.Municipality;
                                d.UhulCode = s.UhulCode; d.Region = s.Region; d.District = s.District; d.Note = s.Note;
                d.HolderType = s.HolderType; d.HolderName = s.HolderName; d.HolderAddress = s.HolderAddress; d.HolderIco = s.HolderIco; d.HolderContact = s.HolderContact;
                d.UserType = s.UserType; d.UserName = s.UserName; d.UserAddress = s.UserAddress; d.UserIco = s.UserIco; d.UserContact = s.UserContact;
                d.MapLatitude = s.MapLatitude; d.MapLongitude = s.MapLongitude; d.MapZoom = s.MapZoom; d.BoundaryGeoJson = s.BoundaryGeoJson;
            });
            await ApplyPlanAsync(c.PlanItems);
            await ApplySimpleAsync(c.GameSeasons, _db.GameSeasons, (d, s) =>
            {
                d.Category = s.Category; d.SpeciesName = s.SpeciesName; d.AgeSexCategory = s.AgeSexCategory; d.ShortName = s.ShortName;
                d.FromDay = s.FromDay; d.FromMonth = s.FromMonth; d.ToDay = s.ToDay; d.ToMonth = s.ToMonth; d.Note = s.Note;
                d.IsNormovana = s.IsNormovana; d.IsNenormovana = s.IsNenormovana;
                d.LegalStatus = s.LegalStatus; d.PlanGroup = s.PlanGroup; d.IsProtected = s.IsProtected; d.CausesDamage = s.CausesDamage;
                                d.HuntFromDay = s.HuntFromDay; d.HuntFromMonth = s.HuntFromMonth; d.HuntToDay = s.HuntToDay; d.HuntToMonth = s.HuntToMonth; d.HuntNote = s.HuntNote;
            });
            await ApplySimpleAsync(c.GameTags, _db.GameTags, (d, s) =>
            {
                d.Number = s.Number; d.Year = s.Year; d.SpeciesName = s.SpeciesName; d.Note = s.Note;
                d.MemberId = s.MemberId is { } m && _memberIds.Contains(m) ? m : null;
            }, prepare: t => { if (t.MemberId is { } m && !_memberIds.Contains(m)) t.MemberId = null; });
            await ApplySimpleAsync(c.Points, _db.Points, (d, s) =>
            {
                d.Name = s.Name; d.Type = s.Type; d.Latitude = s.Latitude; d.Longitude = s.Longitude; d.Note = s.Note;
            });
            await ApplyEventsAsync(c.Events);
            await ApplySimpleAsync(c.Records, _db.Records, (d, s) =>
            {
                d.Date = s.Date; d.GameId = s.GameId; d.WeightKg = s.WeightKg; d.Place = s.Place; d.Note = s.Note;
                d.Latitude = s.Latitude; d.Longitude = s.Longitude;
                d.TagNumber = s.TagNumber; d.CicPoints = s.CicPoints; d.Medal = s.Medal;
                d.PricePerKg = s.PricePerKg; d.VetProtocolNumber = s.VetProtocolNumber; d.Inspector = s.Inspector;
                d.AgeClass = s.AgeClass; d.Origin = s.Origin;

                d.MemberId = s.MemberId is { } m && _memberIds.Contains(m) ? m : null;
            }, prepare: r => { if (r.MemberId is { } m && !_memberIds.Contains(m)) r.MemberId = null; });
            await ApplySimpleAsync(c.Reports, _db.HarvestReports, (d, s) =>
            {
                d.Date = s.Date; d.GameId = s.GameId; d.WeightKg = s.WeightKg; d.Place = s.Place; d.Note = s.Note;
                d.Latitude = s.Latitude; d.Longitude = s.Longitude;
                d.Status = s.Status; d.DecisionNote = s.DecisionNote; d.DecidedOn = s.DecidedOn; d.HarvestRecordId = s.HarvestRecordId;
                d.MemberId = s.MemberId is { } m && _memberIds.Contains(m) ? m : null;
            }, prepare: r => { if (r.MemberId is { } m && !_memberIds.Contains(m)) r.MemberId = null; });

            await FinalizeSentAsync(resp);
            await _db.SaveChangesAsync();
            return received;
        }

        private async Task ApplySimpleAsync<T>(List<T> incoming, DbSet<T> set, Action<T, T> copy, Action<T>? prepare = null) where T : TenantEntity
        {
            if (incoming.Count == 0) return;
            var ids = incoming.Select(i => i.Id).Distinct().ToList();
            var locals = await set.IgnoreQueryFilters().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id);
            foreach (var inc in incoming)
            {
                if (locals.TryGetValue(inc.Id, out var local))
                {
                    if (!Overwritable(local)) continue;
                    copy(local, inc);
                    local.TenantId = inc.TenantId;
                    local.IsDeleted = inc.IsDeleted;
                    local.UpdatedAt = inc.UpdatedAt;
                    SetDirty(local, false);
                }
                else
                {
                    prepare?.Invoke(inc);
                    set.Add(inc);
                    locals[inc.Id] = inc;
                    SetDirty(inc, false);
                }
            }
            await _db.SaveChangesAsync();
        }

        private async Task ApplyPlanAsync(List<HarvestPlanItem> incoming)
        {
            foreach (var inc in incoming)
            {
                // Dvojice se stejným klíčem a jiným id by porušila jedinečnost; ponechá se verze ze serveru.
                var clash = await _db.PlanItems.IgnoreQueryFilters().FirstOrDefaultAsync(p =>
                    p.TenantId == inc.TenantId && p.Year == inc.Year && p.GameId == inc.GameId && p.Id != inc.Id);
                if (clash is not null)
                {
                    _db.PlanItems.Remove(clash);
                    await _db.SaveChangesAsync();
                }
            }
            await ApplySimpleAsync(incoming, _db.PlanItems, (d, s) =>
            {
                d.Year = s.Year; d.GameId = s.GameId; d.PlannedCount = s.PlannedCount;
            });
        }

        private async Task ApplyEventsAsync(List<HuntEvent> incoming)
        {
            if (incoming.Count == 0) return;
            var ids = incoming.Select(i => i.Id).Distinct().ToList();
            var locals = await _db.Events.IgnoreQueryFilters().Include(e => e.Attendances)
                .Where(e => ids.Contains(e.Id)).ToDictionaryAsync(e => e.Id);

            foreach (var inc in incoming)
            {
                var valid = inc.Attendances.Where(a => _memberIds.Contains(a.MemberId)).ToList();
                if (!locals.TryGetValue(inc.Id, out var local))
                {
                    inc.Attendances = valid;
                    _db.Events.Add(inc);
                    locals[inc.Id] = inc;
                    SetDirty(inc, false);
                    continue;
                }

                var overwritable = Overwritable(local);
                if (overwritable)
                {
                    local.Title = inc.Title; local.Type = inc.Type; local.Start = inc.Start; local.Location = inc.Location;
                    local.Capacity = inc.Capacity; local.Note = inc.Note;
                    local.TenantId = inc.TenantId; local.IsDeleted = inc.IsDeleted; local.UpdatedAt = inc.UpdatedAt;
                }

                // Odpovědi se slučují vždy; vyhrává novější změna.
                foreach (var a in valid)
                {
                    var att = local.Attendances.FirstOrDefault(x => x.MemberId == a.MemberId);
                    if (att is null) local.Attendances.Add(new Attendance { MemberId = a.MemberId, Status = a.Status, UpdatedAt = a.UpdatedAt });
                    else if (a.UpdatedAt >= att.UpdatedAt)
                    {
                        att.Status = a.Status;
                        att.UpdatedAt = a.UpdatedAt;
                    }
                }

                if (overwritable) SetDirty(local, false);
            }
            await _db.SaveChangesAsync();
        }

        /// <summary>Odeslané řádky, které se mezitím nezměnily, přestanou být „neodeslané“; odmítnuté se zahodí.</summary>
        private async Task FinalizeSentAsync(SyncResponse resp)
        {
            if (_snap.Fingerprints.Count == 0) return;
            _db.ChangeTracker.Clear();
            var rejected = resp.RejectedIds.ToHashSet();
            var echoed = new HashSet<Guid>();
            foreach (var c in new IEnumerable<TenantEntity>[]
                     { resp.Changes.Members, resp.Changes.Grounds, resp.Changes.PlanItems, resp.Changes.Points, resp.Changes.Events, resp.Changes.Records, resp.Changes.Reports })
                foreach (var e in c) echoed.Add(e.Id);

            await FinalizeAsync(_db.Members, rejected, echoed);
            await FinalizeAsync(_db.Grounds, rejected, echoed);
            await FinalizeAsync(_db.PlanItems, rejected, echoed);
            await FinalizeAsync(_db.Points, rejected, echoed);
            await FinalizeAsync(_db.Records, rejected, echoed);
            await FinalizeAsync(_db.HarvestReports, rejected, echoed);

            var events = await _db.Events.IgnoreQueryFilters().Include(e => e.Attendances)
                .Where(e => EF.Property<bool>(e, "IsDirty")).ToListAsync();
            foreach (var e in events) FinalizeRow(e, rejected, echoed);
        }

        private async Task FinalizeAsync<T>(DbSet<T> set, HashSet<Guid> rejected, HashSet<Guid> echoed) where T : TenantEntity
        {
            var dirty = await set.IgnoreQueryFilters().Where(x => EF.Property<bool>(x, "IsDirty")).ToListAsync();
            foreach (var e in dirty) FinalizeRow(e, rejected, echoed);
        }

        private void FinalizeRow(TenantEntity e, HashSet<Guid> rejected, HashSet<Guid> echoed)
        {
            if (!_snap.Fingerprints.TryGetValue(e.Id, out var fp) || fp != Fingerprint(e)) return;
            if (rejected.Contains(e.Id) && !echoed.Contains(e.Id)) _db.Remove(e);
            else SetDirty(e, false);
        }
    }
}
