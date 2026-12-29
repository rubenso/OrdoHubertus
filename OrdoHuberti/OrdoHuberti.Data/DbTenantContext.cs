using Microsoft.EntityFrameworkCore;
using OrdoHuberti.Shared.Models;
using OrdoHuberti.Shared.Services;

namespace OrdoHuberti.Data;

/// <summary>
/// Aktivní spolek. Při prvním vytvoření připraví databázi (migrace, výchozí data).
/// Zařízení bez spolku (mobil před první synchronizací) dostane zástupný spolek s prázdným Id.
/// </summary>
public sealed class DbTenantContext : ITenantContext
{
    private readonly IDbContextFactory<AppDbContext> _factory;
    private Tenant _current = Placeholder();

    public DbTenantContext(IDbContextFactory<AppDbContext> factory, OrdoDataOptions options)
    {
        _factory = factory;
        DatabaseSeeder.Initialize(factory, options);
        Refresh();
    }

    public Tenant Current => _current;

    /// <summary>True, pokud je v databázi skutečný spolek.</summary>
    public bool HasTenant => _current.Id != Guid.Empty;

    public void Refresh()
    {
        using var db = _factory.CreateDbContext();
        _current = db.Tenants.AsNoTracking().OrderBy(t => t.UpdatedAt).ThenBy(t => t.Name).FirstOrDefault() ?? Placeholder();
    }

    private static Tenant Placeholder() => new() { Id = Guid.Empty, Name = "Nepřipojeno" };
}

/// <summary>Zadání pro založení honitby v zákaznické instanci.</summary>
public sealed record ProvisionRequest(
    string TenantName, string? Ico, string? GroundName, string? UhulCode, decimal AreaHa, double? Latitude, double? Longitude,
    string? HospodarName, string? HospodarEmail, string? HospodarPhone, bool HospodarHunts = true,
    string? HospodarTitleBefore = null, string? HospodarTitleAfter = null,
    // Volitelné údaje z katalogu honiteb (null = jako dříve).
    int? MapZoom = null, string? BoundaryGeoJson = null, string? Region = null, string? District = null, string? Municipality = null,
    GroundPartyType? HolderType = null, string? HolderName = null, GroundPartyType? UserType = null, string? UserName = null, string? UserIco = null);

public static class DatabaseSeeder
{
    public static void Initialize(IDbContextFactory<AppDbContext> factory, OrdoDataOptions options)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(options.DatabasePath));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        using var db = factory.CreateDbContext();
        db.Database.Migrate();

        if (!options.CreateDefaultTenant) return;

        if (!db.Tenants.Any())
        {
            CreateDefaultTenant(db, options);
            db.SaveChanges();
        }

        RenameDefaultTenant(db);
        RenameSecondTenant(db);
        db.SaveChanges();
        RemoveDuplicateHonitby(db);
        EnsureHonitba(db, SecondHonitbaName);
        EnsureHonitba(db, ThirdHonitbaName);
        db.SaveChanges();

        FillGroundProfile(db, DefaultHonitbaName, new GroundSeed("Třebějice, Závsí, Lžín, Dírná", "3110110052", "CZ 31D06330", 1301m, 49.2445, 14.8198, 13));
        FillGroundProfile(db, SecondHonitbaName, new GroundSeed("Komárov", "3110110062", "CZ 31D06396", 604m, 49.2540, 14.5936, 14));
        FillGroundProfile(db, ThirdHonitbaName, new GroundSeed("Zaluží - Vlastiboř", "3110110049", "CZ 31D06329", 1393m, 49.2636, 14.6339, 13));


        CorrectKomarovView(db);
        CorrectVlastiborView(db);
        CutTrebejiceEnclosure(db);
        db.SaveChanges();

        EnsureCleanHonitba(db, options);
        SplitHospodarTitle(db);
        db.SaveChanges();
        CopyDevDataToClean(db);
        db.SaveChanges();

        // Doby lovu se doplní i spolkům, které vznikly před jejich zavedením.
        foreach (var tenantId in db.Tenants.Select(t => t.Id).ToList())
        {
            SeedGameSeasons(db, tenantId);
            SeedLookupLabels(db, tenantId);
            SeedPlanParameters(db, tenantId);
        }
        db.SaveChanges();

        LoadLabelOverrides(db, db.Tenants.OrderBy(t => t.UpdatedAt).ThenBy(t => t.Name).Select(t => t.Id).First());
    }

    /// <summary>
    /// Založí v databázi zákaznické instance honitbu (spolek, profil honitby, hospodáře a výchozí číselníky) bez ukázkových dat.
    /// Opakované volání se stejným názvem nic neduplikuje a vrátí Id existující honitby.
    /// </summary>
    public static Guid ProvisionTenant(IDbContextFactory<AppDbContext> factory, ProvisionRequest request)
    {
        using var db = factory.CreateDbContext();
        var existing = db.Tenants.Where(t => t.Name == request.TenantName).Select(t => t.Id).FirstOrDefault();
        if (existing != Guid.Empty) return existing;

        var latest = db.Tenants.Select(t => t.UpdatedAt).AsEnumerable().DefaultIfEmpty(DateTime.UtcNow).Max();
        var tenant = new Tenant { Name = request.TenantName, Ico = request.Ico, UpdatedAt = latest.AddSeconds(1), MembersOnly = true };
        db.Tenants.Add(tenant);
        db.Grounds.Add(new HuntingGround
        {
            TenantId = tenant.Id, Name = request.GroundName ?? "Honitba " + request.TenantName, UhulCode = request.UhulCode,
            AreaHa = request.AreaHa, MapLatitude = request.Latitude, MapLongitude = request.Longitude, MapZoom = request.MapZoom ?? (request.Latitude is null ? null : 13),
            BoundaryGeoJson = request.BoundaryGeoJson, Region = request.Region, District = request.District, Municipality = request.Municipality,
            HolderType = request.HolderType, HolderName = request.HolderName, UserType = request.UserType, UserName = request.UserName, UserIco = request.UserIco,
        });
        if (!string.IsNullOrWhiteSpace(request.HospodarName))
            db.Members.Add(new Member { TenantId = tenant.Id, FullName = request.HospodarName, TitleBefore = request.HospodarTitleBefore, TitleAfter = request.HospodarTitleAfter, Email = request.HospodarEmail, Phone = request.HospodarPhone, Role = MemberRole.Manager, IsAdmin = true, Hunts = request.HospodarHunts });
        db.SaveChanges();

        SeedGameSeasons(db, tenant.Id);
        SeedLookupLabels(db, tenant.Id);
        SeedPlanParameters(db, tenant.Id);
        db.SaveChanges();
        return tenant.Id;
    }

    /// <summary>Výchozí honitba s dosavadními daty (vývojová); nejstarší, takže zůstává výchozí.</summary>
    public const string DefaultHonitbaName = "MS Karvánek DEV";

    /// <summary>Čistá honitba bez uživatelských dat, přístupná jen majiteli a hospodáři Vladislavu Dvořákovi.</summary>
    public const string CleanHonitbaName = "MS Karvánek";
    private const string CleanHospodarName = "Vladislav Dvořák";
    private const string CleanHospodarTitle = "Ing.";
    private const string SecondHonitbaName = "MS Naděje Komárov";
    private const string ThirdHonitbaName = "MS Hájek Vlastiboř";

    // Výchozí spolek dřív nesl názvy "Třebějice" ("Třbějice" byl překlep). UpdatedAt se nemění, protože podle něj se určuje výchozí spolek.
    private static void RenameDefaultTenant(AppDbContext db)
    {
        foreach (var t in db.Tenants.Where(t => t.Name == "Myslivecký spolek" || t.Name == "Myslivecký spolek Ukázka" || t.Name == "Třbějice" || t.Name == "Třebějice").ToList())
            t.Name = DefaultHonitbaName;

        // Dosavadní honitba "MS Karvánek" se přejmenuje na DEV (jednou; název "MS Karvánek" pak patří čisté honitbě).
        if (db.Tenants.Any(t => t.Name == DefaultHonitbaName)) return;
        var current = db.Tenants.Where(t => t.Name == CleanHonitbaName).AsEnumerable().OrderBy(t => t.UpdatedAt).FirstOrDefault();
        if (current is not null) current.Name = DefaultHonitbaName;
    }

    // Čistá honitba: kopie profilu honitby (kód ÚHÚL, hranice, mapa), bez členů, úlovků, akcí a bodů. Členové jsou jen majitel a hospodář.
    private static void EnsureCleanHonitba(AppDbContext db, OrdoDataOptions options)
    {
        if (db.Tenants.Any(t => t.Name == CleanHonitbaName)) return;
        var dev = db.Tenants.Where(t => t.Name == DefaultHonitbaName).AsEnumerable().OrderBy(t => t.UpdatedAt).FirstOrDefault();
        if (dev is null) return;

        var latest = db.Tenants.Select(t => t.UpdatedAt).AsEnumerable().DefaultIfEmpty(DateTime.UtcNow).Max();
        var tenant = new Tenant { Name = CleanHonitbaName, UpdatedAt = latest.AddSeconds(1), MembersOnly = true };
        db.Tenants.Add(tenant);

        var source = db.Grounds.Where(g => g.TenantId == dev.Id).OrderBy(g => g.Name).FirstOrDefault();
        db.Grounds.Add(source is null
            ? new HuntingGround { TenantId = tenant.Id, Name = "Honitba " + CleanHonitbaName }
            : new HuntingGround
            {
                TenantId = tenant.Id, Name = source.Name, Type = source.Type, Code = source.Code, UhulCode = source.UhulCode,
                Region = source.Region, District = source.District, Note = source.Note, AreaHa = source.AreaHa, Municipality = source.Municipality,
                HolderType = source.HolderType, HolderName = source.HolderName, HolderAddress = source.HolderAddress, HolderIco = source.HolderIco, HolderContact = source.HolderContact,
                UserType = source.UserType, UserName = source.UserName, UserAddress = source.UserAddress, UserIco = source.UserIco, UserContact = source.UserContact,
                MapLatitude = source.MapLatitude, MapLongitude = source.MapLongitude, MapZoom = source.MapZoom, BoundaryGeoJson = source.BoundaryGeoJson,
            });

        if (!string.IsNullOrWhiteSpace(options.OwnerEmail))
        {
            var owner = db.Members.Where(m => m.TenantId == dev.Id && m.Email == options.OwnerEmail).FirstOrDefault();
            db.Members.Add(new Member
            {
                TenantId = tenant.Id,
                FullName = owner?.FullName ?? "Tomáš Hanzálek",
                Email = options.OwnerEmail,
                Phone = owner?.Phone,
                Role = owner is not null && Policies.IsHospodar(owner.Role) ? owner.Role : MemberRole.Manager,
                IsAdmin = true,
                Hunts = owner?.Hunts ?? true,
                FirearmLicenseNumber = owner?.FirearmLicenseNumber,
                FirearmLicenseValidTo = owner?.FirearmLicenseValidTo,
                HuntingTicketNumber = owner?.HuntingTicketNumber,
                HuntingTicketValidTo = owner?.HuntingTicketValidTo,
            });
        }

        // Účet (přihlášení) se mu zřídí v Členech po zadání e-mailu.
        db.Members.Add(new Member { TenantId = tenant.Id, FullName = CleanHospodarName, TitleBefore = CleanHospodarTitle, Role = MemberRole.Manager, IsAdmin = true, Hunts = true });
    }

    // Data z DEV, která nejsou vázaná na osobu (akce bez účasti, leče, místa srazu, plány, dokumenty, škody, sčítání, oznámení bez autora),
    // se přenesou do čisté honitby. Kategorie se přenáší jen když v ní čistá honitba nemá nic (ani smazané záznamy), takže se nic neduplikuje
    // a smazané se neobnoví. Členové, body zájmu a vše vázané na člena (úlovky, brigády, pokladna, krmení, nálezy, polohy, zprávy) se nekopírují.
    private static void CopyDevDataToClean(AppDbContext db)
    {
        var dev = db.Tenants.Where(t => t.Name == DefaultHonitbaName).AsEnumerable().OrderBy(t => t.UpdatedAt).FirstOrDefault();
        var clean = db.Tenants.FirstOrDefault(t => t.Name == CleanHonitbaName);
        if (dev is null || clean is null) return;
        var d = dev.Id;
        var c = clean.Id;

        bool CleanIsEmpty<T>(IQueryable<T> set) where T : TenantEntity => !set.IgnoreQueryFilters().Any(x => x.TenantId == c);
        List<T> Source<T>(IQueryable<T> set) where T : TenantEntity => set.IgnoreQueryFilters().Where(x => x.TenantId == d && !x.IsDeleted).ToList();

        // Řádky seznamu zvěře mají v každé honitbě vlastní Id; páruje se podle skupiny, druhu a kategorie.
        var devGames = db.GameSeasons.IgnoreQueryFilters().Where(s => s.TenantId == d).ToList();
        var cleanGames = db.GameSeasons.IgnoreQueryFilters().Where(s => s.TenantId == c).ToList();
        Guid? MapGame(Guid id)
        {
            var s = devGames.FirstOrDefault(x => x.Id == id);
            return s is null ? null : cleanGames.FirstOrDefault(x => x.Category == s.Category && x.SpeciesName == s.SpeciesName && x.AgeSexCategory == s.AgeSexCategory)?.Id;
        }

        T Clone<T>(T source) where T : TenantEntity
        {
            var copy = (T)db.Entry(source).CurrentValues.ToObject();
            copy.Id = Guid.NewGuid();
            copy.TenantId = c;
            copy.IsDeleted = false;
            return copy;
        }

        void CopyAll<T>(DbSet<T> set, IEnumerable<T> items, Func<T, bool>? adjust = null) where T : TenantEntity
        {
            foreach (var item in items)
            {
                var copy = Clone(item);
                if (adjust is null || adjust(copy)) set.Add(copy);
            }
        }

        if (CleanIsEmpty(db.Events)) CopyAll(db.Events, Source(db.Events));
        if (CleanIsEmpty(db.Lece)) CopyAll(db.Lece, Source(db.Lece));
        if (CleanIsEmpty(db.MeetingPlaces)) CopyAll(db.MeetingPlaces, Source(db.MeetingPlaces));
        if (CleanIsEmpty(db.Documents)) CopyAll(db.Documents, Source(db.Documents));
        if (CleanIsEmpty(db.Damages)) CopyAll(db.Damages, Source(db.Damages));
        if (CleanIsEmpty(db.Announcements)) CopyAll(db.Announcements, Source(db.Announcements).Where(a => a.AuthorMemberId is null));

        if (CleanIsEmpty(db.GameCounts))
            CopyAll(db.GameCounts, Source(db.GameCounts), n =>
            {
                if (MapGame(n.GameId) is not { } g) return false;
                n.GameId = g;
                return true;
            });

        if (CleanIsEmpty(db.PlanItems))
            CopyAll(db.PlanItems, Source(db.PlanItems), n =>
            {
                if (MapGame(n.GameId) is not { } g) return false;
                n.GameId = g;
                n.Id = HarvestPlanItem.CreateId(c, n.Year, g);
                return true;
            });

        if (CleanIsEmpty(db.HuntPlans))
        {
            foreach (var plan in Source(db.HuntPlans))
            {
                var newPlan = Clone(plan);
                db.HuntPlans.Add(newPlan);
                foreach (var line in Source(db.HuntPlanLines).Where(l => l.PlanId == plan.Id))
                {
                    if (MapGame(line.GameId) is not { } g) continue;
                    var newLine = Clone(line);
                    newLine.PlanId = newPlan.Id;
                    newLine.GameId = g;
                    db.HuntPlanLines.Add(newLine);
                }
            }
        }
    }

    // Titul byl dříve součástí jména; po zavedení samostatných polí se rozdělí (jen jednorázově pro dosud nezařazené záznamy).
    private static void SplitHospodarTitle(AppDbContext db)
    {
        foreach (var m in db.Members.IgnoreQueryFilters().Where(m => m.FullName == "Ing. " + CleanHospodarName && m.TitleBefore == null).ToList())
        {
            m.TitleBefore = CleanHospodarTitle;
            m.FullName = CleanHospodarName;
        }
    }

    // Chybné přejmenování založilo druhou honitbu stejného názvu; zůstane ta nejstarší, ostatní se i s daty (kaskádou) smaží.
    private static void RemoveDuplicateHonitby(AppDbContext db)
    {
        foreach (var name in new[] { DefaultHonitbaName, SecondHonitbaName, ThirdHonitbaName })
        {
            var same = db.Tenants.Where(t => t.Name == name).AsEnumerable().OrderBy(t => t.UpdatedAt).ThenBy(t => t.Id).ToList();
            if (same.Count < 2) continue;
            db.Tenants.RemoveRange(same.Skip(1));
            db.SaveChanges();
        }
    }

    private static void RenameSecondTenant(AppDbContext db)
    {
        foreach (var t in db.Tenants.Where(t => t.Name == "Komárov").ToList())
            t.Name = SecondHonitbaName;
    }

    // Údaje z portálu Myslivecký portál (nasemapy.cz). Doplní se jen honitbě, která ještě nemá kód ÚHÚL, takže ruční úpravy zůstanou.
    private sealed record GroundSeed(string Name, string UhulCode, string SvsCode, decimal AreaHa, double Lat, double Lon, int Zoom);

    private static void FillGroundProfile(AppDbContext db, string tenantName, GroundSeed seed)
    {
        var tenantId = db.Tenants.Where(t => t.Name == tenantName).Select(t => t.Id).FirstOrDefault();
        if (tenantId == Guid.Empty) return;
        var ground = db.Grounds.Where(g => g.TenantId == tenantId).OrderBy(g => g.Name).FirstOrDefault();
        // První verze omylem použila údaje obory Rokle; ty se přepíšou správnými.
        var wrongSeed = ground?.UhulCode == "3110606112";
        if (ground is null || (!string.IsNullOrWhiteSpace(ground.UhulCode) && !wrongSeed)) return;

        if (wrongSeed || ground.Name is "Honitba" or "Honitba Ukázková" || ground.Name == "Honitba " + tenantName) ground.Name = seed.Name;
        ground.UhulCode = seed.UhulCode;
        ground.Code = seed.SvsCode;
        ground.AreaHa = seed.AreaHa;
        ground.Region = "Jihočeský kraj";
        ground.District = "Tábor";
        ground.Municipality = "Soběslav";
        if (wrongSeed) { ground.MapLatitude = seed.Lat; ground.MapLongitude = seed.Lon; ground.MapZoom = seed.Zoom; }
        ground.MapLatitude ??= seed.Lat;
        ground.MapLongitude ??= seed.Lon;
        ground.MapZoom ??= seed.Zoom;
    }

    // První střed Vlastiboře ležel v honitbě Hlavatce; přepíše se středem správné honitby, ručně změněné nastavení zůstává.
    private static void CorrectVlastiborView(AppDbContext db)
    {
        var tenantId = db.Tenants.Where(t => t.Name == ThirdHonitbaName).Select(t => t.Id).FirstOrDefault();
        if (tenantId == Guid.Empty) return;
        var ground = db.Grounds.Where(g => g.TenantId == tenantId).OrderBy(g => g.Name).FirstOrDefault();
        if (ground is null || ground.MapLatitude != 49.2897 || ground.MapLongitude != 14.6224) return;
        ground.MapLatitude = 49.2636;
        ground.MapLongitude = 14.6339;
        ground.MapZoom = 13;
    }

    // Původní přibližný střed mapy Komárova (z řezání screenshotu) se přepíše středem a přiblížením celé honitby; ručně změněné nastavení zůstává.
    private static void CorrectKomarovView(AppDbContext db)
    {
        var tenantId = db.Tenants.Where(t => t.Name == SecondHonitbaName).Select(t => t.Id).FirstOrDefault();
        if (tenantId == Guid.Empty) return;
        var ground = db.Grounds.Where(g => g.TenantId == tenantId).OrderBy(g => g.Name).FirstOrDefault();
        if (ground is null || ground.MapLatitude != 49.2501 || ground.MapLongitude != 14.5940 || ground.MapZoom != 13) return;
        ground.MapLatitude = 49.2540;
        ground.MapLongitude = 14.5936;
        ground.MapZoom = 14;
    }

    // Obora u Třebějic (enkláva ležící na hranici honitby, obrys z ÚHÚL) se do uložené hranice přidá jako výřez, aby ji mapa nevyplňovala.
    // Mění se jen hranice s jedním obrysem, do které obora zapadá (většina vrcholů uvnitř); opakované spuštění nic nemění.
    private const string TrebejiceEnclosureJson = "[[14.814529,49.246728],[14.813705,49.246758],[14.813172,49.246803],[14.812566,49.246889],[14.8124,49.246946],[14.812081,49.247007],[14.811712,49.247132],[14.811591,49.247199],[14.810794,49.247466],[14.810694,49.247679],[14.81071,49.248296],[14.810859,49.24908],[14.811021,49.249467],[14.811905,49.249176],[14.811941,49.249342],[14.812248,49.249366],[14.812311,49.249196],[14.812702,49.248986],[14.812902,49.248834],[14.813038,49.248188],[14.813358,49.248166],[14.813907,49.248106],[14.814589,49.248108],[14.814529,49.246728]]";

    private static void CutTrebejiceEnclosure(AppDbContext db)
    {
        var ground = db.Grounds.FirstOrDefault(g => g.UhulCode == "3110110052");
        if (ground is null || string.IsNullOrWhiteSpace(ground.BoundaryGeoJson)) return;
        try
        {
            var root = System.Text.Json.Nodes.JsonNode.Parse(ground.BoundaryGeoJson);
            if (root?["type"]?.GetValue<string>() != "Polygon" || root["coordinates"] is not System.Text.Json.Nodes.JsonArray rings || rings.Count != 1) return;
            var outer = rings[0]!.AsArray().Select(p => (X: p![0]!.GetValue<double>(), Y: p[1]!.GetValue<double>())).ToList();
            var hole = System.Text.Json.Nodes.JsonNode.Parse(TrebejiceEnclosureJson)!.AsArray()
                .Select(p => (X: p![0]!.GetValue<double>(), Y: p[1]!.GetValue<double>())).ToList();
            if (hole.Count(p => PointInRing(p, outer)) * 2 <= hole.Count) return;
            rings.Add(System.Text.Json.Nodes.JsonNode.Parse(TrebejiceEnclosureJson));
            ground.BoundaryGeoJson = root.ToJsonString();
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidOperationException or FormatException or NullReferenceException) { }
    }

    private static bool PointInRing((double X, double Y) pt, List<(double X, double Y)> ring)
    {
        var inside = false;
        for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
            if ((ring[i].Y > pt.Y) != (ring[j].Y > pt.Y) && pt.X < (ring[j].X - ring[i].X) * (pt.Y - ring[i].Y) / (ring[j].Y - ring[i].Y) + ring[i].X)
                inside = !inside;
        return inside;
    }

    // Druhá honitba je zatím pevná; později půjde přidávat z aplikace.
    private static void EnsureHonitba(AppDbContext db, string name)
    {
        if (db.Tenants.Any(t => t.Name == name)) return;
        var latest = db.Tenants.Select(t => t.UpdatedAt).AsEnumerable().DefaultIfEmpty(DateTime.UtcNow).Max();
        var tenant = new Tenant { Name = name, UpdatedAt = latest.AddSeconds(1) };
        db.Tenants.Add(tenant);
        db.Grounds.Add(new HuntingGround { TenantId = tenant.Id, Name = "Honitba " + name });
    }

    private static void CreateDefaultTenant(AppDbContext db, OrdoDataOptions options)
    {
        var tenant = new Tenant { Name = DefaultHonitbaName };
        db.Tenants.Add(tenant);
        db.Grounds.Add(new HuntingGround
        {
            TenantId = tenant.Id,
            Name = options.SeedDemoData ? "Honitba Ukázková" : "Honitba",
            Code = options.SeedDemoData ? "CZ-0000" : null,
            AreaHa = options.SeedDemoData ? 1250m : 0m,
        });

        if (options.SeedDemoData) SeedDemo(db, tenant.Id);
    }

    private static void SeedGameSeasons(AppDbContext db, Guid tenantId)
    {
        // Smazané doby lovu se nepočítají jako chybějící, aby se seed neobnovoval.
        if (db.GameSeasons.IgnoreQueryFilters().Any(s => s.TenantId == tenantId))
        {
            GameSeasonCatalog.ApplyIllustrativeSelection(db.GameSeasons.Where(s => s.TenantId == tenantId));
            GameSeasonCatalog.ApplyTestSelection(db.GameSeasons.Where(s => s.TenantId == tenantId));
            return;
        }
        var created = GameSeasonCatalog.Create(tenantId).ToList();
        GameSeasonCatalog.ApplyTestSelection(created);
        db.GameSeasons.AddRange(created);
    }

    /// <summary>Doplní výchozí lhůty a parametry plánování (podle zákona č. 449/2001 Sb. a vyhlášky č. 553/2004 Sb.); hodnoty, které hospodář změnil nebo smazal, se nepřepisují.</summary>
    private static void SeedPlanParameters(AppDbContext db, Guid tenantId)
    {
        var existing = db.PlanParameters.IgnoreQueryFilters()
            .Where(x => x.TenantId == tenantId)
            .Select(x => x.Code)
            .ToHashSet();

        var order = 0;
        void Add(string code, string name, PlanParameterKind kind, int? day = null, int? month = null, DateOnly? date = null, decimal? number = null, string? note = null)
        {
            order++;
            if (existing.Contains(code)) return;
            db.PlanParameters.Add(new PlanParameter { TenantId = tenantId, Code = code, Name = name, Kind = kind, Day = day, Month = month, Date = date, Number = number, SortOrder = order, Note = note });
        }

        const PlanParameterKind DM = PlanParameterKind.DayMonth;
        Add(PlanParameterCodes.HuntYearStart, "Začátek hospodářského roku", DM, 1, 4);
        Add(PlanParameterCodes.HuntYearEnd, "Konec hospodářského roku", DM, 31, 3);
        Add(PlanParameterCodes.HuntYearSpecialStart, "Začátek hospodářského roku – sele, lončák, krocan divoký", DM, 25, 4);
        Add(PlanParameterCodes.HuntYearSpecialEnd, "Konec hospodářského roku – sele, lončák, krocan divoký", DM, 24, 4);
        Add(PlanParameterCodes.SpringCountDay, "Rozhodný den jarního kmenového stavu", DM, 31, 3, note: "Stavy zvěře k tomuto dni vstupují do plánu jako „předpokládaný“ a „sčítaný“ stav.");
        Add(PlanParameterCodes.Wave1, "Termín plánu – 1. část (spárkatá zvěř, péče o zvěř, počty loveckých psů)", DM, 25, 4, note: "Mysl 1, 4 a 6.");
        Add(PlanParameterCodes.Wave2, "Termín plánu – 2. část (drobná zvěř, ostatní lovené druhy, společné lovy)", DM, 25, 7, note: "Mysl 2, 3 a 5.");
        Add(PlanParameterCodes.CountSendDays, "Odeslání výsledků jarního sčítání úřadu (dnů)", PlanParameterKind.Days, number: 5, note: "Písemně nejpozději do uvedeného počtu dnů od termínu sčítání stanoveného úřadem.");
        Add(PlanParameterCodes.HolderDocsDays, "Podklady držitele honitby – nejméně dnů před termínem zpracování", PlanParameterKind.Days, number: 15, note: "Škody na porostech, výsledky kontrolních ploch, původní záměr honitby.");
        Add(PlanParameterCodes.IsemFrom, "Plány se vkládají do systému ISEM od", PlanParameterKind.Date, date: new DateOnly(2027, 4, 1));
        Add(PlanParameterCodes.IsemHolderDays, "Lhůta pro vyjádření držitele v systému ISEM (dnů)", PlanParameterKind.Days, number: 15);
        Add(PlanParameterCodes.IdealClass1, "Ideální podíl lovu samců – I. věková třída", PlanParameterKind.Percent, number: 50);
        Add(PlanParameterCodes.IdealClass2, "Ideální podíl lovu samců – II. věková třída", PlanParameterKind.Percent, number: 20);
        Add(PlanParameterCodes.IdealClass3, "Ideální podíl lovu samců – III. věková třída", PlanParameterKind.Percent, number: 30);
    }

    /// <summary>Doplní výchozí názvy číselníků, které spolek ještě nemá (existující přepsané názvy se nemění).</summary>
    private static void SeedLookupLabels(AppDbContext db, Guid tenantId)
    {
        var existing = db.LookupLabels.IgnoreQueryFilters()
            .Where(x => x.TenantId == tenantId)
            .AsEnumerable()
            .Select(x => (x.Kind, x.Code))
            .ToHashSet();

        foreach (var (kind, code, label) in Labels.Defaults())
        {
            if (existing.Contains((kind, code))) continue;
            db.LookupLabels.Add(new LookupLabel { TenantId = tenantId, Kind = kind, Code = code, Label = label });
        }
    }

    /// <summary>Načte přepsané názvy číselníků spolku do Labels (používá se v Administraci i při startu).</summary>
    internal static void LoadLabelOverrides(AppDbContext db, Guid tenantId) =>
        Labels.SetOverrides(db.LookupLabels.AsNoTracking()
            .Where(x => x.TenantId == tenantId)
            .AsEnumerable()
            .Select(x => (x.Kind, x.Code, x.Label))
            .ToList());

    private static void SeedDemo(AppDbContext db, Guid t)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var jan = new Member { TenantId = t, FullName = "Jan Novák", Email = "jan@example.cz", Role = MemberRole.Manager, FirearmLicenseValidTo = today.AddYears(2), HuntingTicketValidTo = today.AddMonths(8), FeePaid = true, BrigadeHours = 12 };
        var petr = new Member { TenantId = t, FullName = "Petr Svoboda", Email = "petr@example.cz", Role = MemberRole.Member, FirearmLicenseValidTo = today.AddDays(20), HuntingTicketValidTo = today.AddMonths(5), FeePaid = false, BrigadeHours = 4 };
        var karel = new Member { TenantId = t, FullName = "Karel Dvořák", Email = "karel@example.cz", Role = MemberRole.Treasurer, FirearmLicenseValidTo = today.AddYears(1), HuntingTicketValidTo = today.AddDays(-10), FeePaid = true, BrigadeHours = 8 };
        var host = new Member { TenantId = t, FullName = "Host Ukázkový", Email = "host@example.cz", Role = MemberRole.Guest };
        db.Members.AddRange(jan, petr, karel, host);

        var now = DateTime.UtcNow;
        db.Events.AddRange(
            new HuntEvent
            {
                TenantId = t, Title = "Podzimní společný lov", Type = EventType.Drive,
                Start = DateTime.Today.AddDays(9).AddHours(8), Location = "Sraz u myslivny", Capacity = 12,
                Attendances =
                {
                    new Attendance { MemberId = jan.Id, Status = AttendanceStatus.Yes, UpdatedAt = now },
                    new Attendance { MemberId = petr.Id, Status = AttendanceStatus.Maybe, UpdatedAt = now },
                },
            },
            new HuntEvent
            {
                TenantId = t, Title = "Brigáda – oprava posedů", Type = EventType.Brigade,
                Start = DateTime.Today.AddDays(3).AddHours(9), Location = "Revír Za lesem",
            },
            new HuntEvent
            {
                TenantId = t, Title = "Členská schůze", Type = EventType.Meeting,
                Start = DateTime.Today.AddDays(21).AddHours(18), Location = "Hostinec U Lípy",
            });

        db.MeetingPlaces.AddRange(
            new MeetingPlace { TenantId = t, Name = "Hostinec U Lípy" },
            new MeetingPlace { TenantId = t, Name = "Revír Za lesem" },
            new MeetingPlace { TenantId = t, Name = "Sraz u myslivny" });

        var year = DateTime.Today.Year;
        Guid Game(string species, string category) => GameSeasonCatalog.IdFor(t, species, category);
        void Plan(Guid game, int n) =>
            db.PlanItems.Add(new HarvestPlanItem { Id = HarvestPlanItem.CreateId(t, year, game), TenantId = t, Year = year, GameId = game, PlannedCount = n });
        Plan(Game("Srnec obecný", "srnec, II. věková třída"), 6);
        Plan(Game("Srnec obecný", "srnec, III. věková třída"), 4);
        Plan(Game("Srnec obecný", "srna"), 8);
        Plan(Game("Prase divoké", "samec"), 10);
        Plan(Game("Prase divoké", "samice"), 10);
        Plan(Game("Liška obecná", "všechny"), 6);

        db.Records.AddRange(
            new HarvestRecord { TenantId = t, Date = today.AddDays(-12), GameId = Game("Srnec obecný", "srnec, III. věková třída"), MemberId = jan.Id, WeightKg = 17.5m, Place = "Posed U potoka" },
            new HarvestRecord { TenantId = t, Date = today.AddDays(-5), GameId = Game("Prase divoké", "samec"), MemberId = petr.Id, WeightKg = 62m, Place = "Remíz" },
            new HarvestRecord { TenantId = t, Date = today.AddDays(-2), GameId = Game("Liška obecná", "všechny"), MemberId = jan.Id });

        db.Points.AddRange(
            new PointOfInterest { TenantId = t, Name = "Posed U potoka", Type = PointType.HighSeat, Latitude = 49.7512, Longitude = 15.3341 },
            new PointOfInterest { TenantId = t, Name = "Krmelec Pod lesem", Type = PointType.Feeder, Latitude = 49.7544, Longitude = 15.3398 },
            new PointOfInterest { TenantId = t, Name = "Slanisko Remíz", Type = PointType.SaltLick });
    }
}
