using Microsoft.EntityFrameworkCore;
using OrdoHuberti.Shared.Models;

namespace OrdoHuberti.Data;

/// <summary>Co se při kopii honitby přeneslo (počty záznamů).</summary>
public sealed record HonitbaCopyResult(int Species, int Labels, int Parameters, int Data)
{
    public override string ToString() => $"zvěř {Species}, číselníky {Labels}, parametry {Parameters}, data {Data}";
}

/// <summary>
/// Zkopíruje honitbu z jedné databáze (instance) do již založené honitby v jiné databázi: profil honitby, nastavení druhů zvěře,
/// názvy číselníků a lhůty plánování; volitelně i data, která nejsou vázaná na osobu. Členové, úlovky, škody (jména vlastníků pozemků),
/// pokladna, polohy a zprávy se nikdy nekopírují. Zdrojová databáze se jen čte.
/// </summary>
public static class HonitbaCopier
{
    public static HonitbaCopyResult Copy(AppDbContext source, AppDbContext target, Guid sourceTenantId, Guid targetTenantId, bool includeData)
    {
        var tenantName = target.Tenants.Where(t => t.Id == targetTenantId).Select(t => t.Name).First();
        CopyGround(source, target, sourceTenantId, targetTenantId, tenantName);
        var species = CopyGameSettings(source, target, sourceTenantId, targetTenantId);
        var labels = CopyLabels(source, target, sourceTenantId, targetTenantId);
        var parameters = CopyParameters(source, target, sourceTenantId, targetTenantId);
        target.SaveChanges();

        var data = includeData ? CopyData(source, target, sourceTenantId, targetTenantId) : 0;
        target.SaveChanges();
        return new HonitbaCopyResult(species, labels, parameters, data);
    }

    private static string? Fill(string? current, string? fromSource) => string.IsNullOrWhiteSpace(current) ? fromSource : current;

    private static void CopyGround(AppDbContext source, AppDbContext target, Guid s, Guid t, string tenantName)
    {
        var from = source.Grounds.IgnoreQueryFilters().Where(g => g.TenantId == s && !g.IsDeleted).OrderBy(g => g.Name).FirstOrDefault()
            ?? throw new InvalidOperationException("Zdrojová honitba nemá profil honitby.");
        var to = target.Grounds.IgnoreQueryFilters().Where(g => g.TenantId == t).OrderBy(g => g.Name).FirstOrDefault();
        if (to is null)
        {
            to = new HuntingGround { TenantId = t, Name = from.Name };
            target.Grounds.Add(to);
        }

        // Vyplňuje se jen to, co v cíli chybí, takže hospodářem zadané údaje v cíli zůstanou.
        if (string.IsNullOrWhiteSpace(to.Name) || to.Name == "Honitba " + tenantName) to.Name = from.Name;
        if (to.Type == GroundType.Free) to.Type = from.Type;
        to.Code = Fill(to.Code, from.Code);
        to.UhulCode = Fill(to.UhulCode, from.UhulCode);
        to.Region = Fill(to.Region, from.Region);
        to.District = Fill(to.District, from.District);
        to.Municipality = Fill(to.Municipality, from.Municipality);
        to.Note = Fill(to.Note, from.Note);
        if (to.AreaHa == 0m) to.AreaHa = from.AreaHa;
        to.HolderType ??= from.HolderType;
        to.HolderName = Fill(to.HolderName, from.HolderName);
        to.HolderAddress = Fill(to.HolderAddress, from.HolderAddress);
        to.HolderIco = Fill(to.HolderIco, from.HolderIco);
        to.HolderContact = Fill(to.HolderContact, from.HolderContact);
        to.UserType ??= from.UserType;
        to.UserName = Fill(to.UserName, from.UserName);
        to.UserAddress = Fill(to.UserAddress, from.UserAddress);
        to.UserIco = Fill(to.UserIco, from.UserIco);
        to.UserContact = Fill(to.UserContact, from.UserContact);
        to.MapLatitude ??= from.MapLatitude;
        to.MapLongitude ??= from.MapLongitude;
        to.MapZoom ??= from.MapZoom;
        to.BoundaryGeoJson = Fill(to.BoundaryGeoJson, from.BoundaryGeoJson);
    }

    // Řádky seznamu zvěře mají v každé databázi vlastní Id; páruje se podle skupiny, druhu a kategorie.
    private static string GameKey(GameSeason g) => $"{g.Category}|{g.SpeciesName}|{g.AgeSexCategory}";

    private static int CopyGameSettings(AppDbContext source, AppDbContext target, Guid s, Guid t)
    {
        var from = source.GameSeasons.IgnoreQueryFilters().Where(g => g.TenantId == s && !g.IsDeleted).ToList();
        var to = target.GameSeasons.IgnoreQueryFilters().Where(g => g.TenantId == t).ToList().GroupBy(GameKey).ToDictionary(g => g.Key, g => g.First());
        foreach (var g in from)
        {
            if (!to.TryGetValue(GameKey(g), out var row))
            {
                row = new GameSeason { TenantId = t, Category = g.Category, SpeciesName = g.SpeciesName, AgeSexCategory = g.AgeSexCategory };
                target.GameSeasons.Add(row);
            }
            row.IsDeleted = false;
            row.ShortName = g.ShortName;
            row.FromDay = g.FromDay; row.FromMonth = g.FromMonth; row.ToDay = g.ToDay; row.ToMonth = g.ToMonth; row.Note = g.Note;
            row.HuntFromDay = g.HuntFromDay; row.HuntFromMonth = g.HuntFromMonth; row.HuntToDay = g.HuntToDay; row.HuntToMonth = g.HuntToMonth; row.HuntNote = g.HuntNote;
            row.IsNormovana = g.IsNormovana; row.IsNenormovana = g.IsNenormovana;
            row.LegalStatus = g.LegalStatus; row.PlanGroup = g.PlanGroup; row.IsProtected = g.IsProtected; row.CausesDamage = g.CausesDamage;
        }
        return from.Count;
    }

    private static int CopyLabels(AppDbContext source, AppDbContext target, Guid s, Guid t)
    {
        var from = source.LookupLabels.IgnoreQueryFilters().Where(l => l.TenantId == s && !l.IsDeleted).ToList();
        var to = target.LookupLabels.IgnoreQueryFilters().Where(l => l.TenantId == t).ToList().GroupBy(l => (l.Kind, l.Code)).ToDictionary(g => g.Key, g => g.First());
        foreach (var l in from)
        {
            if (!to.TryGetValue((l.Kind, l.Code), out var row))
            {
                row = new LookupLabel { TenantId = t, Kind = l.Kind, Code = l.Code };
                target.LookupLabels.Add(row);
            }
            row.IsDeleted = false;
            row.Label = l.Label;
        }
        return from.Count;
    }

    private static int CopyParameters(AppDbContext source, AppDbContext target, Guid s, Guid t)
    {
        var from = source.PlanParameters.IgnoreQueryFilters().Where(p => p.TenantId == s && !p.IsDeleted).ToList();
        var to = target.PlanParameters.IgnoreQueryFilters().Where(p => p.TenantId == t).ToList().GroupBy(p => p.Code).ToDictionary(g => g.Key, g => g.First());
        foreach (var p in from)
        {
            if (!to.TryGetValue(p.Code, out var row))
            {
                row = new PlanParameter { TenantId = t, Code = p.Code };
                target.PlanParameters.Add(row);
            }
            row.IsDeleted = false;
            row.Name = p.Name; row.Kind = p.Kind; row.Day = p.Day; row.Month = p.Month; row.Date = p.Date; row.Number = p.Number;
            row.SortOrder = p.SortOrder; row.Note = p.Note;
        }
        return from.Count;
    }

    // Kategorie se přenáší jen když v ní cíl nemá nic (ani smazané záznamy), takže se nic neduplikuje.
    private static int CopyData(AppDbContext source, AppDbContext target, Guid s, Guid t)
    {
        var count = 0;
        bool TargetIsEmpty<T>(IQueryable<T> set) where T : TenantEntity => !set.IgnoreQueryFilters().Any(x => x.TenantId == t);
        List<T> Source<T>(IQueryable<T> set) where T : TenantEntity => set.IgnoreQueryFilters().Where(x => x.TenantId == s && !x.IsDeleted).ToList();

        var sourceGames = source.GameSeasons.IgnoreQueryFilters().Where(g => g.TenantId == s).ToList();
        var targetGames = target.GameSeasons.IgnoreQueryFilters().Where(g => g.TenantId == t).ToList();
        Guid? MapGame(Guid id)
        {
            var g = sourceGames.FirstOrDefault(x => x.Id == id);
            return g is null ? null : targetGames.FirstOrDefault(x => GameKey(x) == GameKey(g))?.Id;
        }

        T Clone<T>(T item) where T : TenantEntity
        {
            var copy = (T)source.Entry(item).CurrentValues.ToObject();
            copy.Id = Guid.NewGuid();
            copy.TenantId = t;
            copy.IsDeleted = false;
            copy.UpdatedAt = DateTime.UtcNow;
            return copy;
        }

        void CopyAll<T>(DbSet<T> set, IEnumerable<T> items, Func<T, bool>? adjust = null) where T : TenantEntity
        {
            foreach (var item in items)
            {
                var copy = Clone(item);
                if (adjust is not null && !adjust(copy)) continue;
                set.Add(copy);
                count++;
            }
        }

        if (TargetIsEmpty(target.Events)) CopyAll(target.Events, Source(source.Events));
        if (TargetIsEmpty(target.Lece)) CopyAll(target.Lece, Source(source.Lece));
        if (TargetIsEmpty(target.MeetingPlaces)) CopyAll(target.MeetingPlaces, Source(source.MeetingPlaces));
        if (TargetIsEmpty(target.Documents)) CopyAll(target.Documents, Source(source.Documents));
        if (TargetIsEmpty(target.Announcements)) CopyAll(target.Announcements, Source(source.Announcements).Where(a => a.AuthorMemberId is null));

        if (TargetIsEmpty(target.GameCounts))
            CopyAll(target.GameCounts, Source(source.GameCounts), n =>
            {
                if (MapGame(n.GameId) is not { } g) return false;
                n.GameId = g;
                return true;
            });

        if (TargetIsEmpty(target.PlanItems))
            CopyAll(target.PlanItems, Source(source.PlanItems), n =>
            {
                if (MapGame(n.GameId) is not { } g) return false;
                n.GameId = g;
                n.Id = HarvestPlanItem.CreateId(t, n.Year, g);
                return true;
            });

        if (TargetIsEmpty(target.HuntPlans))
        {
            var lines = Source(source.HuntPlanLines);
            foreach (var plan in Source(source.HuntPlans))
            {
                var newPlan = Clone(plan);
                target.HuntPlans.Add(newPlan);
                count++;
                foreach (var line in lines.Where(l => l.PlanId == plan.Id))
                {
                    if (MapGame(line.GameId) is not { } g) continue;
                    var newLine = Clone(line);
                    newLine.PlanId = newPlan.Id;
                    newLine.GameId = g;
                    target.HuntPlanLines.Add(newLine);
                    count++;
                }
            }
        }
        return count;
    }
}
