using System.Globalization;
using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using OrdoHuberti.Data;
using OrdoHuberti.Shared.Models;
using OrdoHuberti.Shared.Services;
using static OrdoHuberti.Web.Services.Import.EMyslivostParser;

namespace OrdoHuberti.Web.Services.Import;

/// <summary>Jak naložit s osobou (lovec, držitel plomby), kterou nelze najít mezi členy.</summary>
public enum PersonAction { CreateGuest, Unassigned, Existing }

public sealed class PersonChoice
{
    public string Name { get; init; } = "";
    public string Key { get; init; } = "";
    public int Rows { get; set; }
    public PersonAction Action { get; set; } = PersonAction.CreateGuest;
    public Guid? PickedId { get; set; }
}

public sealed class SpeciesChoice
{
    public string Species { get; init; } = "";
    public string? Sex { get; init; }
    public string Key { get; init; } = "";
    public int Rows { get; set; }
    /// <summary>Řádek seznamu zvěře spolku; prázdné = řádky se zvěří přeskočí.</summary>
    public Guid? GameId { get; set; }
    public bool Auto { get; init; }
}

public sealed record ExistingMember(Guid Id, string FullName);

internal sealed class ExistingData
{
    public List<ExistingMember> Members { get; } = new();
    public List<GameSeason> Seasons { get; } = new();
    public HashSet<string> Tags { get; } = new();
    public HashSet<string> HarvestTags { get; } = new();
    public HashSet<string> HarvestKeys { get; } = new();
    public HashSet<string> LedgerKeys { get; } = new();
}

public sealed class ImportPlan
{
    public List<ParsedFile> Files { get; } = new();
    public List<SpeciesChoice> Species { get; } = new();
    public List<PersonChoice> People { get; } = new();
    public List<string> Warnings { get; } = new();
    public IReadOnlyList<ExistingMember> ExistingMembers { get; internal set; } = Array.Empty<ExistingMember>();
    public IReadOnlyList<GameSeason> Seasons { get; internal set; } = Array.Empty<GameSeason>();

    /// <summary>Převzít funkce z eMyslivosti (hospodář, předseda, pokladník…); jinak se členové založí jako řadoví.</summary>
    public bool ApplyRoles { get; set; } = true;
    public bool BackupFirst { get; set; } = true;
    internal ExistingData Existing { get; set; } = new();
}

public sealed class ImportOutcome
{
    public List<Member> Members { get; } = new();
    public List<GameTag> Tags { get; } = new();
    public List<HarvestRecord> Harvests { get; } = new();
    public List<LedgerEntry> Ledger { get; } = new();
    public int MembersExisting { get; set; }
    public int TagsExisting { get; set; }
    public int HarvestsExisting { get; set; }
    public int LedgerExisting { get; set; }
    public int Skipped { get; set; }
    public List<string> Issues { get; } = new();
    public string? BackupName { get; set; }
    public string? BackupError { get; set; }

    internal void Issue(string text)
    {
        if (Issues.Count < 60 && !Issues.Contains(text)) Issues.Add(text);
    }
}

/// <summary>Import dat z eMyslivosti (exporty .xlsx) do aktivní honitby. Nic nepřepisuje ani nemaže; existující záznamy přeskakuje.</summary>
public sealed class EMyslivostImporter
{
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private readonly IDbContextFactory<AppDbContext> _factory;
    private readonly ITenantContext _tenant;
    private readonly BackupStore _backups;

    public EMyslivostImporter(IDbContextFactory<AppDbContext> factory, ITenantContext tenant, BackupStore backups)
    {
        _factory = factory;
        _tenant = tenant;
        _backups = backups;
    }

    public ParsedFile Parse(string fileName, Stream stream) => EMyslivostParser.Parse(fileName, stream);

    private async Task AuthorizeAsync(AppDbContext db, ClaimsPrincipal principal)
    {
        if (principal.Identity?.IsAuthenticated != true || principal.GetTenantId() != _tenant.Current.Id ||
            principal.GetMemberId() is not { } memberId || _tenant.Current.Id == Guid.Empty)
            throw new UnauthorizedAccessException();

        var member = await db.Members.AsNoTracking().SingleOrDefaultAsync(m => m.Id == memberId && m.TenantId == _tenant.Current.Id);
        if (member is null || !Policies.IsManage(member.Role)) throw new UnauthorizedAccessException();
    }

    /// <summary>Připraví plán importu: načte stávající data honitby, navrhne přiřazení zvěře a osob.</summary>
    public async Task<ImportPlan> BuildPlanAsync(ClaimsPrincipal principal, IEnumerable<ParsedFile> files)
    {
        var tid = _tenant.Current.Id;
        await using var db = await _factory.CreateDbContextAsync();
        await AuthorizeAsync(db, principal);

        var plan = new ImportPlan();
        plan.Files.AddRange(files.Where(f => f.Error is null && f.Kind != ImportFileKind.Unknown));
        var ex = await LoadExistingAsync(db, tid);
        plan.Existing = ex;
        plan.ExistingMembers = ex.Members.OrderBy(m => m.FullName, StringComparer.CurrentCultureIgnoreCase).ToList();
        plan.Seasons = ex.Seasons.OrderBy(s => s.Category).ThenBy(s => s.SpeciesName).ThenBy(s => s.AgeSexCategory).ToList();

        await CheckGroundAsync(db, tid, plan);

        // zvěř: dvojice druh + pohlaví z úlovků a plomb
        var pairs = plan.Files.SelectMany(f => f.Harvests.Select(h => (h.Species, h.Sex)).Concat(f.Seals.Where(s => s.Species is not null).Select(s => (s.Species!, s.Sex))));
        foreach (var g in pairs.GroupBy(p => SpeciesKey(p.Item1, p.Item2)))
        {
            var first = g.First();
            var match = GameMatcher.Match(first.Item1, first.Item2, ex.Seasons);
            plan.Species.Add(new SpeciesChoice { Species = first.Item1, Sex = first.Item2, Key = g.Key, Rows = g.Count(), GameId = match?.Id, Auto = match is not null });
        }
        plan.Species.Sort((a, b) => (a.GameId is null ? 0 : 1).CompareTo(b.GameId is null ? 0 : 1));

        // osoby, které nejsou členy ani v nahraných souborech členů
        var known = ex.Members.Select(m => PersonKey(m.FullName)).ToHashSet();
        foreach (var p in plan.Files.Where(f => f.Kind is ImportFileKind.Members or ImportFileKind.FeeHunters).SelectMany(f => f.People))
            known.Add(PersonKey(p.FullName));
        var names = plan.Files.SelectMany(f => f.Harvests.Select(h => h.Hunter).Concat(f.Seals.Select(s => s.Holder)))
            .Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n!.Trim());
        foreach (var g in names.GroupBy(PersonKey).Where(g => g.Key.Length > 0 && !known.Contains(g.Key)))
            plan.People.Add(new PersonChoice { Name = g.First(), Key = g.Key, Rows = g.Count() });

        return plan;
    }

    /// <summary>Spočítá, co by se importovalo (bez zápisu do databáze).</summary>
    public ImportOutcome Preview(ImportPlan plan) => Resolve(plan, plan.Existing, _tenant.Current.Id);

    /// <summary>Provede import v jedné transakci. Před importem volitelně udělá zálohu.</summary>
    public async Task<ImportOutcome> ExecuteAsync(ClaimsPrincipal principal, ImportPlan plan)
    {
        if (!await Gate.WaitAsync(0)) throw new InvalidOperationException("Jiný import právě probíhá.");
        try
        {
            var tid = _tenant.Current.Id;
            await using var db = await _factory.CreateDbContextAsync();
            await AuthorizeAsync(db, principal);

            string? backupName = null, backupError = null;
            if (plan.BackupFirst)
            {
                try { backupName = (await _backups.CreateAsync()).Name; }
                catch (Exception ex) { backupError = ex.Message; }
            }

            var existing = await LoadExistingAsync(db, tid);
            var outcome = Resolve(plan, existing, tid);
            outcome.BackupName = backupName;
            outcome.BackupError = backupError;

            db.Members.AddRange(outcome.Members);
            db.GameTags.AddRange(outcome.Tags);
            db.Records.AddRange(outcome.Harvests);
            db.Ledger.AddRange(outcome.Ledger);
            await db.SaveChangesAsync();
            return outcome;
        }
        finally
        {
            Gate.Release();
        }
    }

    private static async Task<ExistingData> LoadExistingAsync(AppDbContext db, Guid tid)
    {
        var ex = new ExistingData();
        foreach (var m in await db.Members.AsNoTracking().Where(m => m.TenantId == tid).Select(m => new { m.Id, m.FullName }).ToListAsync())
            ex.Members.Add(new ExistingMember(m.Id, m.FullName));
        ex.Seasons.AddRange(await db.GameSeasons.AsNoTracking().Where(s => s.TenantId == tid).ToListAsync());
        foreach (var t in await db.GameTags.AsNoTracking().Where(t => t.TenantId == tid).Select(t => t.Number).ToListAsync())
            ex.Tags.Add(SealKey(t));
        foreach (var r in await db.Records.AsNoTracking().Where(r => r.TenantId == tid).Select(r => new { r.Date, r.GameId, r.MemberId, r.TagNumber }).ToListAsync())
        {
            if (!string.IsNullOrWhiteSpace(r.TagNumber)) ex.HarvestTags.Add(SealKey(r.TagNumber));
            ex.HarvestKeys.Add(HarvestKey(r.Date, r.GameId, r.MemberId));
        }
        foreach (var l in await db.Ledger.AsNoTracking().Where(l => l.TenantId == tid).Select(l => new { l.Date, l.Kind, l.Amount, l.DocumentNumber, l.Description }).ToListAsync())
            ex.LedgerKeys.Add(LedgerKey(l.Date, l.Kind, l.Amount, l.DocumentNumber, l.Description));
        return ex;
    }

    private static async Task CheckGroundAsync(AppDbContext db, Guid tid, ImportPlan plan)
    {
        var codes = plan.Files.Select(f => f.GroundCode).Where(c => c is not null).Select(c => c!).Distinct().ToList();
        if (codes.Count > 1) plan.Warnings.Add($"Soubory pocházejí z různých honiteb ({string.Join(", ", codes)}).");
        var ground = await db.Grounds.AsNoTracking().Where(g => g.TenantId == tid).OrderBy(g => g.Name).FirstOrDefaultAsync();
        var own = new[] { ground?.Code, ground?.UhulCode }.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => CodeKey(c!)).ToList();
        foreach (var code in codes)
            if (own.Count > 0 && !own.Any(o => o.Contains(CodeKey(code)) || CodeKey(code).Contains(o)))
                plan.Warnings.Add($"Kód honitby v souboru ({code}) se liší od kódu honitby v aplikaci ({ground?.Code ?? ground?.UhulCode}). Zkontrolujte, že importujete do správné honitby.");
    }

    private static string CodeKey(string s) => Regex.Replace(s, @"\s", "").ToUpperInvariant();

    // --- klíče a pomocné funkce ---

    internal static string SealKey(string? s) => Regex.Replace(s ?? "", @"\s", "").ToUpperInvariant();

    private static string SpeciesKey(string species, string? sex) => Norm(species) + "|" + Norm(sex);

    private static string HarvestKey(DateOnly d, Guid game, Guid? member) => $"{d:yyyy-MM-dd}|{game:N}|{member:N}";

    private static string LedgerKey(DateOnly d, LedgerKind kind, decimal amount, string? doc, string? desc) =>
        $"{d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}|{(int)kind}|{amount.ToString("0.00", CultureInfo.InvariantCulture)}|{Norm(doc)}|{Norm(desc)}";

    private static readonly HashSet<string> TitleWords = new() { "phd", "csc", "dis", "mba", "dr", "drsc" };

    private static List<string> NameTokens(string? name) =>
        (name ?? "").Split(new[] { ' ', ',', '\u00A0' }, StringSplitOptions.RemoveEmptyEntries)
            .Where(t => !t.EndsWith('.') && !TitleWords.Contains(Norm(t)))
            .ToList();

    /// <summary>Jméno bez titulů a bez ohledu na pořadí slov („Novák Jan“ = „Jan Novák“).</summary>
    internal static string PersonKey(string? name) =>
        string.Join(' ', NameTokens(name).Select(Norm).Where(t => t.Length > 0).OrderBy(t => t, StringComparer.Ordinal));

    /// <summary>Jméno z eMyslivosti je ve tvaru „Příjmení Jméno“; v aplikaci se ukládá „Jméno Příjmení“.</summary>
    private static string GuestName(string name)
    {
        var t = NameTokens(name);
        return t.Count <= 1 ? string.Join(' ', t) : string.Join(' ', t.Skip(1)) + " " + t[0];
    }

    private static int HuntYear(DateOnly d) => d.Month >= 4 ? d.Year : d.Year - 1;

    private static MemberRole RoleOf(string? function, ImportOutcome o)
    {
        var n = Norm(function);
        if (n.Length == 0 || n is "clen" or "clen spolku" or "clen ms") return MemberRole.Member;
        if (n.Contains("hospodar")) return MemberRole.Manager;
        if (n.Contains("predsed") || n.Contains("starosta") || n.Contains("jednatel")) return MemberRole.Chairman;
        if (n.Contains("pokladnik")) return MemberRole.Treasurer;
        if (n.Contains("honec")) return MemberRole.Beater;
        if (n.Contains("adept") || n.Contains("uchazec") || n.Contains("cekatel") || n.Contains("kandidat")) return MemberRole.Candidate;
        if (n.StartsWith("host")) return MemberRole.Guest;
        o.Issue($"Funkce „{function}“ nebyla rozpoznána, člen je založen jako řadový.");
        return MemberRole.Member;
    }

    private static LedgerCategory CategoryOf(string? category, string? text)
    {
        var n = Norm(category + " " + text);
        if (n.Contains("prispev") || n.Contains("clensk")) return LedgerCategory.Fee;
        if (n.Contains("najem") || n.Contains("pacht")) return LedgerCategory.Lease;
        if (n.Contains("krm") || n.Contains("prikrm")) return LedgerCategory.Feed;
        if (n.Contains("vybaven") || n.Contains("zarizeni") || n.Contains("material")) return LedgerCategory.Equipment;
        if (n.Contains("skod")) return LedgerCategory.Damage;
        if (n.Contains("pojist")) return LedgerCategory.Insurance;
        if (n.Contains("akce") || n.Contains("hon ") || n.EndsWith(" hon") || n.Contains("nahanka")) return LedgerCategory.Event;
        return LedgerCategory.Other;
    }

    private static int? RomanAge(string? s)
    {
        if (s is null) return null;
        var m = Regex.Match(s.Trim(), @"^(I{1,3})\b");
        return m.Success ? m.Groups[1].Length : null;
    }

    // --- jádro: z plánu a stávajících dat vytvoří nové záznamy ---

    internal static ImportOutcome Resolve(ImportPlan plan, ExistingData ex, Guid tenantId)
    {
        var o = new ImportOutcome();
        var now = DateTime.UtcNow;
        var people = new Dictionary<string, Guid>();
        foreach (var m in ex.Members) people.TryAdd(PersonKey(m.FullName), m.Id);
        var memberIds = ex.Members.Select(m => m.Id).ToHashSet();
        var tags = new HashSet<string>(ex.Tags);
        var harvestTags = new HashSet<string>(ex.HarvestTags);
        var harvestKeys = new HashSet<string>(ex.HarvestKeys);
        var ledgerKeys = new HashSet<string>(ex.LedgerKeys);
        var seasons = ex.Seasons.ToDictionary(s => s.Id);
        var choices = plan.Species.GroupBy(s => s.Key).ToDictionary(g => g.Key, g => g.First());
        var personChoices = plan.People.GroupBy(p => p.Key).ToDictionary(g => g.Key, g => g.First());

        Guid? Person(string? name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            var key = PersonKey(name);
            if (key.Length == 0) return null;
            if (people.TryGetValue(key, out var id)) return id;
            var choice = personChoices.GetValueOrDefault(key);
            switch (choice?.Action ?? PersonAction.CreateGuest)
            {
                case PersonAction.Unassigned: return null;
                case PersonAction.Existing:
                    return choice!.PickedId is { } picked && memberIds.Contains(picked) ? picked : null;
            }
            var guest = new Member { TenantId = tenantId, FullName = GuestName(name), Role = MemberRole.Guest, Hunts = true, UpdatedAt = now };
            o.Members.Add(guest);
            people[key] = guest.Id;
            return guest.Id;
        }

        GameSeason? Game(string? species, string? sex) =>
            species is not null && choices.GetValueOrDefault(SpeciesKey(species, sex))?.GameId is { } id && seasons.TryGetValue(id, out var s) ? s : null;

        // 1) členové a poplatkoví lovci
        foreach (var f in plan.Files.Where(f => f.Kind is ImportFileKind.Members or ImportFileKind.FeeHunters).OrderBy(f => f.Kind))
        foreach (var p in f.People)
        {
            var key = PersonKey(p.FullName);
            if (key.Length == 0) continue;
            if (people.ContainsKey(key)) { o.MembersExisting++; continue; }
            var member = new Member
            {
                TenantId = tenantId, FullName = p.FullName, Phone = p.Phone, Hunts = true, UpdatedAt = now,
                Role = f.Kind == ImportFileKind.FeeHunters ? MemberRole.Guest : plan.ApplyRoles ? RoleOf(p.Function, o) : MemberRole.Member
            };
            o.Members.Add(member);
            people[key] = member.Id;
        }

        var sealRows = plan.Files.SelectMany(f => f.Seals).GroupBy(s => SealKey(s.Number)).ToDictionary(g => g.Key, g => g.First());
        var harvestRows = plan.Files.SelectMany(f => f.Harvests).Where(h => !string.IsNullOrWhiteSpace(h.SealNumber))
            .GroupBy(h => SealKey(h.SealNumber)).ToDictionary(g => g.Key, g => g.First());

        // 2) plomby
        foreach (var s in sealRows.Values)
        {
            var key = SealKey(s.Number);
            if (tags.Contains(key)) { o.TagsExisting++; continue; }
            var state = Norm(s.State);
            if (Regex.IsMatch(state, "zrus|zneplat|znic|ztrac|neplatn|stornov"))
            {
                o.Skipped++;
                o.Issue($"Plomba {s.Number} má stav „{s.State}“ a nebyla importována.");
                continue;
            }

            var used = state.StartsWith("pouzit");
            var game = Game(s.Species, s.Sex);
            var date = s.HarvestDate ?? harvestRows.GetValueOrDefault(key)?.Date ?? (s.ChangedOn is { } c ? DateOnly.FromDateTime(c) : DateOnly.FromDateTime(DateTime.Today));
            var holder = Person(s.Holder);
            o.Tags.Add(new GameTag
            {
                TenantId = tenantId, Number = s.Number, Year = HuntYear(date), SpeciesName = game?.SpeciesName ?? s.Species, MemberId = holder, UpdatedAt = now,
                Note = used || state.Length == 0 ? null : $"Stav v eMyslivosti: {s.State}"
            });
            tags.Add(key);

            // použitá plomba bez úlovku v souboru úlovků: úlovek se založí z údajů plomby
            if (used && !harvestRows.ContainsKey(key))
            {
                if (s.HarvestDate is null && s.ChangedOn is null && harvestRows.GetValueOrDefault(key) is null) { o.Skipped++; o.Issue($"U použité plomby {s.Number} chybí datum úlovku."); continue; }
                if (game is null) { o.Skipped++; o.Issue($"U použité plomby {s.Number} nebyla přiřazena zvěř, úlovek nebyl založen."); continue; }
                AddHarvest(date, game, holder, s.Number, null, "Import z eMyslivosti (z plomby).", s.AgeClass);
            }
        }

        // 3) úlovky
        foreach (var h in plan.Files.SelectMany(f => f.Harvests))
        {
            var tag = string.IsNullOrWhiteSpace(h.SealNumber) ? null : h.SealNumber.Trim();
            var game = Game(h.Species, h.Sex);
            if (game is null) { o.Skipped++; o.Issue($"Úlovek {h.Species} ({h.Date:d. M. yyyy}) nemá přiřazenou zvěř a byl přeskočen."); continue; }
            var weight = h.Hvk is > 0 ? h.Hvk : h.Fh is > 0 ? h.Fh : null;
            var price = h.PricePerKg is > 0 ? h.PricePerKg : h.Total is > 0 && weight is > 0 ? Math.Round(h.Total.Value / weight.Value, 2) : null;
            var note = "Import z eMyslivosti." + (h.HuntType is null ? "" : $" Druh lovu: {h.HuntType}.") + (h.Use is null ? "" : $" Využití: {h.Use}.");
            var age = tag is not null && sealRows.TryGetValue(SealKey(tag), out var sr) ? sr.AgeClass : null;
            AddHarvest(h.Date, game, Person(h.Hunter), tag, weight, note, age, price);
        }

        void AddHarvest(DateOnly date, GameSeason game, Guid? member, string? tag, decimal? weight, string note, string? ageText, decimal? price = null)
        {
            var tagKey = tag is null ? null : SealKey(tag);
            var key = HarvestKey(date, game.Id, member);
            if (tagKey is not null ? harvestTags.Contains(tagKey) : harvestKeys.Contains(key)) { o.HarvestsExisting++; return; }
            int? age = null;
            if (game.Category == GameGroups.Sparkata && GameMatcher.Classify(game.AgeSexCategory) == SexClass.Male && RomanAge(ageText) is { } a) age = a;
            o.Harvests.Add(new HarvestRecord
            {
                TenantId = tenantId, Date = date, GameId = game.Id, MemberId = member, TagNumber = tag, WeightKg = weight,
                PricePerKg = price, Note = note, AgeClass = age, UpdatedAt = now
            });
            if (tagKey is not null) harvestTags.Add(tagKey);
            harvestKeys.Add(key);
        }

        // 4) peněžní deník
        foreach (var f in plan.Files.Where(f => f.Kind == ImportFileKind.Ledger))
        {
            var pos = f.Ledger.Where(l => l.Amount > 0).Sum(l => l.Amount);
            var neg = -f.Ledger.Where(l => l.Amount < 0).Sum(l => l.Amount);
            var flip = false;
            if (f.SummaryIncome is { } inc && f.SummaryExpense is { } exp)
            {
                if (pos == inc && neg == exp) { }
                else if (pos == exp && neg == inc && (pos != neg)) flip = true;
                else o.Issue($"Součty peněžního deníku (příjem {pos:0.##}, výdej {neg:0.##}) neodpovídají hlavičce souboru (příjem {inc:0.##}, výdej {exp:0.##}). Zkontrolujte druh záznamů.");
            }

            foreach (var l in f.Ledger)
            {
                var income = (l.Amount >= 0) != flip;
                var kind = income ? LedgerKind.Income : LedgerKind.Expense;
                var amount = Math.Abs(l.Amount);
                var category = CategoryOf(l.Category, l.Text);
                var description = string.Join(" ", new[] { l.Text, l.Category is not null && category == LedgerCategory.Other ? $"[{l.Category}]" : null }.Where(x => !string.IsNullOrWhiteSpace(x)));
                if (l.CreatedBy is not null) description = $"{description} (eMyslivost: {l.CreatedBy})".Trim();
                var key = LedgerKey(l.Date, kind, amount, l.Number, description);
                if (!ledgerKeys.Add(key)) { o.LedgerExisting++; continue; }
                o.Ledger.Add(new LedgerEntry
                {
                    TenantId = tenantId, Date = l.Date, Kind = kind, Category = category, Amount = amount,
                    DocumentNumber = l.Number, Description = description.Length == 0 ? null : description, UpdatedAt = now
                });
            }
        }

        return o;
    }
}

public enum SexClass { Any, Male, Female, Young }

/// <summary>Přiřazení druhu a pohlaví z eMyslivosti k řádku seznamu zvěře spolku.</summary>
internal static class GameMatcher
{
    private static readonly HashSet<string> Males = new() { "samec", "jelen", "danek", "srnec", "muflon", "kamzik", "kozel", "kohout", "jelenec", "kanec", "sika" };
    private static readonly HashSet<string> Females = new() { "samice", "lan", "srna", "danela", "muflonka", "kamzice", "koza", "slepice", "bachyne", "jelenka" };

    public static SexClass Classify(string? text)
    {
        var n = Norm(text);
        if (n.Length == 0 || n.StartsWith("vsechn")) return SexClass.Any;
        if (n.StartsWith("zver do") || n.StartsWith("mlad") || n.StartsWith("kolouch") || n.StartsWith("kuzle") || n.StartsWith("sele") || n.StartsWith("lonak")) return SexClass.Young;
        var first = n.Split(' ', ',')[0];
        if (Males.Contains(first)) return SexClass.Male;
        if (Females.Contains(first)) return SexClass.Female;
        return SexClass.Any;
    }

    public static GameSeason? Match(string species, string? sex, List<GameSeason> seasons)
    {
        var sp = Norm(species);
        var rows = seasons.Where(s => Norm(s.SpeciesName) == sp).ToList();
        if (rows.Count == 0)
        {
            var near = seasons.Where(s => Norm(s.SpeciesName) is { Length: > 0 } n && (n.StartsWith(sp) || sp.StartsWith(n))).ToList();
            if (near.Select(s => Norm(s.SpeciesName)).Distinct().Count() == 1) rows = near;
        }
        if (rows.Count == 0) return null;
        if (rows.Count == 1) return rows[0];

        var wanted = Norm(sex) switch
        {
            var n when n.Contains("samice") => SexClass.Female,
            var n when n.Contains("samec") => SexClass.Male,
            var n when n.StartsWith("mlad") => SexClass.Young,
            _ => SexClass.Any
        };
        if (wanted != SexClass.Any)
        {
            var exact = rows.Where(r => Classify(r.AgeSexCategory) == wanted).ToList();
            if (exact.Count == 1) return exact[0];
        }
        var all = rows.Where(r => Classify(r.AgeSexCategory) == SexClass.Any).ToList();
        return all.Count == 1 ? all[0] : null;
    }
}
