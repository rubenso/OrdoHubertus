using Microsoft.EntityFrameworkCore;
using OrdoHuberti.Shared.Models;
using OrdoHuberti.Shared.Services;

namespace OrdoHuberti.Data;

/// <summary>Výsledek doplnění testovacích dat.</summary>
public sealed record TestDataResult(bool Created, string Message);

/// <summary>
/// Doplní do vývojové honitby vymyšlená testovací data (členové všech rolí, zvěř typická pro jižní Čechy, úlovky, akce všech typů,
/// plány, škody, krmení, pokladna ...). Jména, e-maily (@test.example), čísla dokladů a souřadnice jsou smyšlené.
/// Opakované volání nic neduplikuje: pokud v honitbě už jsou testovací členové, nedělá se nic.
/// </summary>
public static class TestDataSeeder
{
    public const string EmailDomain = "@test.example";

    private sealed record Person(string First, string Last, string? Before, MemberRole Role, bool Admin, bool Hunts, bool Fee, string Email, int LicenseDays, int TicketDays);

    public static TestDataResult Seed(IDbContextFactory<AppDbContext> factory, Guid tenantId)
    {
        using var db = factory.CreateDbContext();
        var tenant = db.Tenants.FirstOrDefault(t => t.Id == tenantId);
        if (tenant is null) return new(false, "Honitba neexistuje.");
        if (db.Members.IgnoreQueryFilters().Any(m => m.TenantId == tenantId && m.Email != null && m.Email.EndsWith(EmailDomain)))
            return new(false, "Testovací data už v honitbě jsou, nic se nepřidávalo.");

        var today = DateOnly.FromDateTime(DateTime.Today);
        var rnd = new Random(2026);
        var ground = db.Grounds.Where(g => g.TenantId == tenantId).OrderBy(g => g.Name).FirstOrDefault();
        var lat0 = ground?.MapLatitude ?? 49.2445;
        var lon0 = ground?.MapLongitude ?? 14.8198;

        // Všechny souřadnice (body zájmu, úlovky, nálezy, škody, leče) musí ležet uvnitř hranice honitby; bez hranice se rozptýlí kolem středu.
        var boundary = SeedBoundary.Parse(ground?.BoundaryGeoJson);
        (double Lat, double Lon) Spot()
        {
            if (boundary is not null)
            {
                for (var i = 0; i < 2000; i++)
                {
                    var lon = boundary.MinLon + rnd.NextDouble() * (boundary.MaxLon - boundary.MinLon);
                    var lat = boundary.MinLat + rnd.NextDouble() * (boundary.MaxLat - boundary.MinLat);
                    if (boundary.Contains(lon, lat)) return (Math.Round(lat, 5), Math.Round(lon, 5));
                }
            }
            return (Math.Round(lat0 + (rnd.NextDouble() - 0.5) * 0.02, 5), Math.Round(lon0 + (rnd.NextDouble() - 0.5) * 0.04, 5));
        }

        // ---------- Zvěř v honitbě ----------
        var seasons = db.GameSeasons.Where(s => s.TenantId == tenantId).ToList();
        GameSeason? G(string species, string cat) => seasons.FirstOrDefault(s => s.SpeciesName == species && CatKey(s.AgeSexCategory) == cat);
        GameSeason? Any(string species) => seasons.Where(s => s.SpeciesName == species).OrderBy(s => s.AgeSexCategory).FirstOrDefault();

        string[] normed = ["Srnec obecný", "Prase divoké", "Jelen evropský", "Daněk skvrnitý", "Muflon", "Zajíc polní", "Bažant obecný"];
        string[] notNormed = ["Kachna divoká", "Holub hřivnáč", "Husa polní", "Husa velká", "Králík divoký", "Liška obecná", "Jezevec lesní", "Kuna lesní", "Straka obecná", "Vrána obecná", "Mýval severní"];
        foreach (var s in seasons)
        {
            var changed = false;
            if (normed.Contains(s.SpeciesName) && !s.IsNormovana) { s.IsNormovana = true; changed = true; }
            if (notNormed.Contains(s.SpeciesName) && !s.IsNenormovana && !s.IsNormovana) { s.IsNenormovana = true; changed = true; }
            if (changed && !s.HasHuntSeason) s.CopySeasonToHunt();
        }

        // ---------- Členové ----------
        var people = new Person[]
        {
            new("Jaroslav", "Kolář", "Ing.", MemberRole.Manager, true, true, true, "jaroslav.kolar", 900, 300),
            new("Miroslav", "Beneš", "MUDr.", MemberRole.Chairman, false, true, true, "miroslav.benes", 700, 250),
            new("Zdeněk", "Vondráček", null, MemberRole.Treasurer, false, true, true, "zdenek.vondracek", 500, 200),
            new("Pavel", "Šindelář", null, MemberRole.Admin, true, true, true, "pavel.sindelar", 800, 330),
            new("Josef", "Havlík", null, MemberRole.Member, false, true, true, "josef.havlik", 1200, 280),
            new("Václav", "Kubát", null, MemberRole.Member, false, true, true, "vaclav.kubat", 20, 150),
            new("Milan", "Růžička", null, MemberRole.Member, false, true, false, "milan.ruzicka", 400, -30),
            new("František", "Tůma", null, MemberRole.Member, false, false, true, "frantisek.tuma", 600, 100),
            new("Jiří", "Pech", "Ing.", MemberRole.Member, false, true, true, "jiri.pech", 1000, 350),
            new("Jana", "Svobodová", null, MemberRole.Member, false, false, true, "jana.svobodova", 300, 220),
            new("Ladislav", "Mareš", null, MemberRole.Beater, false, false, false, "ladislav.mares", 0, 0),
            new("Karel", "Pokorný", null, MemberRole.Beater, false, false, false, "karel.pokorny", 0, 0),
            new("Tomáš", "Jelínek", null, MemberRole.Candidate, false, false, false, "tomas.jelinek", 0, 0),
            new("Lukáš", "Doležal", null, MemberRole.Candidate, false, false, false, "lukas.dolezal", 0, 0),
            new("Roman", "Fiala", null, MemberRole.Guest, false, false, false, "roman.fiala", 365, 90),
            new("Petra", "Nováková", "Mgr.", MemberRole.Guest, false, false, false, "petra.novakova", 0, 0),
        };

        var members = new List<Member>();
        var n = 0;
        foreach (var p in people)
        {
            n++;
            members.Add(new Member
            {
                TenantId = tenantId, FullName = $"{p.First} {p.Last}", TitleBefore = p.Before, Email = p.Email + EmailDomain,
                Phone = $"+420 777 100 {n:000}", Role = p.Role, IsAdmin = p.Admin, Hunts = p.Hunts, FeePaid = p.Fee,
                FirearmLicenseNumber = p.LicenseDays != 0 ? $"ZP {41000 + n * 37}" : null,
                FirearmLicenseValidTo = p.LicenseDays != 0 ? today.AddDays(p.LicenseDays) : null,
                HuntingTicketNumber = p.TicketDays != 0 ? $"LL {2020 + n}/{100 + n * 7}" : null,
                HuntingTicketValidTo = p.TicketDays != 0 ? today.AddDays(p.TicketDays) : null,
            });
        }
        db.Members.AddRange(members);
        Member M(string last) => members.First(m => m.FullName.EndsWith(" " + last));
        var hospodar = M("Kolář");
        var hunters = members.Where(m => m.Hunts && Policies.IsFullMember(m.Role)).ToList();

        // ---------- Místa srazu ----------
        var places = db.MeetingPlaces.Where(p => p.TenantId == tenantId).Select(p => p.Name).ToHashSet();
        string[] meet = ["Myslivna Třebějice", "Hostinec U Lípy", "Kaplička ve Závsí", "Kulturní dům Lžín", "Rybník Dírná – hráz"];
        foreach (var name in meet.Where(m => !places.Contains(m)))
            db.MeetingPlaces.Add(new MeetingPlace { TenantId = tenantId, Name = name });

        // ---------- Body zájmu ----------
        PointOfInterest Poi(string name, PointType type)
        {
            var spot = Spot();
            var p = new PointOfInterest
            {
                TenantId = tenantId, Name = name, Type = type,
                Latitude = spot.Lat,
                Longitude = spot.Lon,
            };
            db.Points.Add(p);
            return p;
        }
        var seatCreek = Poi("Posed U potoka", PointType.HighSeat);
        Poi("Posed Na Rovině", PointType.HighSeat);
        Poi("Posed Pod Borovicemi", PointType.HighSeat);
        Poi("Posed Závsí – remíz", PointType.HighSeat);
        var feeder1 = Poi("Krmelec Lžín", PointType.Feeder);
        var feeder2 = Poi("Krmelec Dírná", PointType.Feeder);
        var salt1 = Poi("Solník U lesa", PointType.SaltLick);
        var salt2 = Poi("Solník Na Kopci", PointType.SaltLick);
        var field1 = Poi("Políčko pro zvěř Třebějice", PointType.GameField);
        Poi("Zásypová místa u remízku", PointType.Other);

        // ---------- Akce všech typů ----------
        var events = new List<(HuntEvent E, string Who)>();
        void Ev(string title, EventType type, int days, int hour, string place, int? cap, string who, string? note = null)
        {
            var e = new HuntEvent { TenantId = tenantId, Title = title, Type = type, Start = DateTime.Today.AddDays(days).AddHours(hour), Location = place, Capacity = cap, Note = note };
            events.Add((e, who));
        }
        Ev("Jarní sčítání zvěře", EventType.Census, -240, 6, "Myslivna Třebějice", 14, "all", "Sčítání na krmelcích a posedech podle pokynu OSSM.");
        Ev("Brigáda – oprava posedů", EventType.Brigade, -140, 8, "Myslivna Třebějice", null, "all");
        Ev("Zkoušky adeptů myslivosti", EventType.Exam, -120, 9, "Kulturní dům Lžín", null, "exam");
        Ev("Podzimní lov na kachny", EventType.Hunt, -60, 6, "Rybník Dírná – hráz", 10, "hunt");
        Ev("Naháňka na černou zvěř – Závsí", EventType.Drive, -45, 8, "Kaplička ve Závsí", 24, "drive", "Přihlášení honců do předchozího dne. Zbraň pouze střelci na stanovištích.");
        Ev("Společný hon na zajíce", EventType.Hunt, -30, 8, "Hostinec U Lípy", 20, "drive");
        Ev("Hon na bažanty – Lžín", EventType.Hunt, -14, 9, "Kulturní dům Lžín", 18, "drive");
        Ev("Naháňka – Dírná", EventType.Drive, -9, 8, "Myslivna Třebějice", 22, "drive");
        Ev("Brigáda – krmelce a solníky", EventType.Brigade, 3, 8, "Myslivna Třebějice", null, "all");
        Ev("Poslední leč", EventType.PosledniLec, 9, 14, "Hostinec U Lípy", 40, "party", "Vyhodnocení honu, tradiční leč, hosté vítáni.");
        Ev("Naháňka na prasata – Třebějice", EventType.Drive, 16, 8, "Kaplička ve Závsí", 24, "drive");
        Ev("Společný lov na lišku", EventType.Hunt, 23, 7, "Myslivna Třebějice", 12, "hunt");
        Ev("Výroční členská schůze", EventType.Meeting, 37, 18, "Hostinec U Lípy", null, "members", "Program: zpráva hospodáře, plán chovu a lovu, pokladna, různé.");
        Ev("Myslivecký ples", EventType.MyslivecSkyPles, 44, 19, "Kulturní dům Lžín", 120, "party");
        Ev("Jarní sčítání zvěře", EventType.Census, 120, 6, "Myslivna Třebějice", 14, "all");
        Ev("Zkoušky z myslivosti", EventType.Exam, 140, 9, "Kulturní dům Lžín", null, "exam");

        var statuses = new[] { AttendanceStatus.Yes, AttendanceStatus.Yes, AttendanceStatus.Yes, AttendanceStatus.Maybe, AttendanceStatus.No, AttendanceStatus.Pending };
        var now = DateTime.UtcNow;
        foreach (var (e, who) in events)
        {
            IEnumerable<Member> invited = who switch
            {
                "hunt" => members.Where(m => m.Hunts && Policies.IsFullMember(m.Role)),
                "drive" => members.Where(m => (m.Hunts && Policies.IsFullMember(m.Role)) || m.Role is MemberRole.Beater or MemberRole.Candidate),
                "exam" => members.Where(m => m.Role is MemberRole.Candidate || m.Id == hospodar.Id || m.Role == MemberRole.Chairman),
                "party" => members,
                "members" => members.Where(m => Policies.IsFullMember(m.Role)),
                _ => members.Where(m => m.Role != MemberRole.Guest),
            };
            var past = e.Start < DateTime.Now;
            var i = 0;
            foreach (var m in invited)
            {
                i++;
                var status = past ? (i % 7 == 0 ? AttendanceStatus.No : AttendanceStatus.Yes) : statuses[(i + e.Title.Length) % statuses.Length];
                e.Attendances.Add(new Attendance { MemberId = m.Id, Status = status, UpdatedAt = now });
            }
            db.Events.Add(e);
        }

        // ---------- Úlovky a plomby ----------
        DateOnly Past(int month, int day)
        {
            var d = new DateOnly(today.Year, month, Math.Min(day, DateTime.DaysInMonth(today.Year, month)));
            return d >= today ? d.AddYears(-1) : d;
        }

        var tagNo = 0;
        var harvests = new List<HarvestRecord>();
        string[] spots = ["Posed U potoka", "Posed Na Rovině", "Posed Pod Borovicemi", "Posed Závsí – remíz", "Kaplička ve Závsí", "Rybník Dírná", "Lžín – pole"];
        void Hv(string species, string cat, int month, int day, decimal? kg, int? ageClass = null, GameOrigin? origin = null, decimal? cic = null, TrophyMedal? medal = null, decimal? price = null, int shooter = -1, int count = 1)
        {
            var game = G(species, cat);
            if (game is null) return;
            for (var k = 0; k < count; k++)
            {
                var shooterMember = hunters[(shooter >= 0 ? shooter : rnd.Next(hunters.Count)) % hunters.Count];
                var hoofed = game.Category == GameGroups.Sparkata;
                var spot = Spot();
                var r = new HarvestRecord
                {
                    TenantId = tenantId, Date = Past(month, day), GameId = game.Id, MemberId = shooterMember.Id,
                    WeightKg = kg is { } w ? Math.Round(w + (decimal)(rnd.NextDouble() - 0.5) * 2m, 1) : null,
                    Place = spots[rnd.Next(spots.Length)],
                    Latitude = spot.Lat,
                    Longitude = spot.Lon,
                    AgeClass = ageClass, Origin = origin, CicPoints = cic, Medal = medal, PricePerKg = price,
                };
                if (hoofed)
                {
                    tagNo++;
                    var year = r.Date.Month >= 4 ? r.Date.Year : r.Date.Year - 1;
                    r.TagNumber = $"TST-{year}-{tagNo:000}";
                    db.GameTags.Add(new GameTag { TenantId = tenantId, Number = r.TagNumber, Year = year, SpeciesName = species, MemberId = shooterMember.Id });
                    if (species == "Prase divoké")
                    {
                        r.VetProtocolNumber = $"VP-{r.Date.Year}/{tagNo:000}";
                        r.Inspector = hospodar.FullName;
                    }
                }
                harvests.Add(r);
            }
        }

        Hv("Srnec obecný", "srnec", 5, 12, 17.5m, 3, cic: 112.4m, medal: TrophyMedal.Bronze, price: 60, shooter: 0);
        Hv("Srnec obecný", "srnec", 5, 25, 15.8m, 2, price: 60, shooter: 4);
        Hv("Srnec obecný", "srnec", 6, 8, 13.9m, 1, price: 60, shooter: 5);
        Hv("Srnec obecný", "srnec", 7, 19, 19.2m, 3, cic: 124.8m, medal: TrophyMedal.Silver, price: 60, shooter: 1);
        Hv("Srnec obecný", "srnec", 8, 30, 16.1m, 2, price: 60, shooter: 8);
        Hv("Srnec obecný", "srnec", 9, 14, 15.2m, 2, price: 60);
        Hv("Srnec obecný", "srna", 9, 20, 14.5m, price: 55);
        Hv("Srnec obecný", "srna", 10, 8, 15.0m, price: 55);
        Hv("Srnec obecný", "srna", 11, 12, 14.2m, price: 55);
        Hv("Srnec obecný", "zvěř do 2 let věku", 10, 15, 9.8m, price: 55, count: 3);
        Hv("Prase divoké", "samec", 1, 20, 78m, price: 35, shooter: 2);
        Hv("Prase divoké", "samec", 12, 6, 92m, price: 35, shooter: 3);
        Hv("Prase divoké", "samice", 2, 11, 64m, price: 35);
        Hv("Prase divoké", "samice", 10, 25, 71m, price: 35);
        Hv("Prase divoké", "zvěř do 2 let věku", 11, 3, 35m, price: 35, count: 4);
        Hv("Prase divoké", "zvěř do 2 let věku", 12, 14, 28m, price: 35, count: 5);
        Hv("Jelen evropský", "jelen", 9, 28, 195m, 3, cic: 178.5m, medal: TrophyMedal.Bronze, price: 70, shooter: 0);
        Hv("Jelen evropský", "laň", 11, 15, 105m, price: 60);
        Hv("Jelen evropský", "laň", 12, 9, 98m, price: 60);
        Hv("Jelen evropský", "zvěř do 2 let věku", 12, 9, 62m, price: 60);
        Hv("Daněk skvrnitý", "daněk", 10, 5, 62m, 3, cic: 165.3m, medal: TrophyMedal.Bronze, price: 65);
        Hv("Daněk skvrnitý", "daněla", 11, 20, 38m, price: 60);
        Hv("Muflon", "muflon", 10, 10, 38m, 2, cic: 188.0m, medal: TrophyMedal.Bronze, price: 55);
        Hv("Zajíc polní", "všechny", 11, 14, 3.8m, origin: GameOrigin.Wild, count: 3);
        Hv("Zajíc polní", "všechny", 11, 28, 3.9m, origin: GameOrigin.Wild, count: 4);
        Hv("Zajíc polní", "všechny", 12, 12, 4.1m, origin: GameOrigin.Wild, count: 5);
        Hv("Bažant obecný", "kohout", 10, 25, 1.1m, origin: GameOrigin.Aviary, count: 4);
        Hv("Bažant obecný", "kohout", 11, 8, 1.2m, origin: GameOrigin.Wild, count: 3);
        Hv("Bažant obecný", "kohout", 12, 5, 1.1m, origin: GameOrigin.Aviary, count: 3);
        Hv("Kachna divoká", "všechny", 9, 14, 1.0m, origin: GameOrigin.Wild, count: 3);
        Hv("Kachna divoká", "všechny", 10, 12, 1.1m, origin: GameOrigin.Wild, count: 3);
        Hv("Holub hřivnáč", "všechny", 8, 20, 0.5m, origin: GameOrigin.Wild, count: 2);
        Hv("Holub hřivnáč", "všechny", 9, 27, 0.5m, origin: GameOrigin.Wild, count: 2);
        Hv("Husa polní", "všechny", 11, 21, 3.1m, origin: GameOrigin.Wild, count: 2);
        Hv("Liška obecná", "všechny", 11, 9, 6.2m);
        Hv("Liška obecná", "všechny", 12, 2, 5.8m);
        Hv("Liška obecná", "všechny", 12, 18, 6.5m, count: 2);
        Hv("Jezevec lesní", "všechny", 9, 19, 11m);
        Hv("Jezevec lesní", "všechny", 10, 20, 12m);
        Hv("Kuna lesní", "všechny", 11, 30, 1.4m);
        Hv("Vrána obecná", "všechny", 8, 10, 0.5m, count: 2);
        Hv("Straka obecná", "všechny", 10, 12, 0.2m);
        Hv("Mýval severní", "všechny", 12, 3, 6.9m);
        db.Records.AddRange(harvests);

        // Plomby navíc: přidělené členům a ve skladu.
        var tagYear = today.Month >= 4 ? today.Year : today.Year - 1;
        for (var i = 0; i < 18; i++)
        {
            tagNo++;
            db.GameTags.Add(new GameTag
            {
                TenantId = tenantId, Number = $"TST-{tagYear}-{tagNo:000}", Year = tagYear,
                SpeciesName = i % 3 == 0 ? "Srnec obecný" : i % 3 == 1 ? "Prase divoké" : null,
                MemberId = i < 8 ? hunters[i % hunters.Count].Id : null,
            });
        }

        // ---------- Plán odlovu a plán chovu a lovu ----------
        var planYear = today.Month >= 4 ? today.Year : today.Year - 1;
        void PlanItem(string species, string cat, int count)
        {
            if (G(species, cat) is not { } g) return;
            var id = HarvestPlanItem.CreateId(tenantId, planYear, g.Id);
            if (db.PlanItems.IgnoreQueryFilters().Any(x => x.Id == id)) return;
            db.PlanItems.Add(new HarvestPlanItem { Id = id, TenantId = tenantId, Year = planYear, GameId = g.Id, PlannedCount = count });
        }
        PlanItem("Srnec obecný", "srnec", 8);
        PlanItem("Srnec obecný", "srna", 10);
        PlanItem("Srnec obecný", "zvěř do 2 let věku", 12);
        PlanItem("Prase divoké", "samec", 8);
        PlanItem("Prase divoké", "samice", 8);
        PlanItem("Prase divoké", "zvěř do 2 let věku", 25);
        PlanItem("Jelen evropský", "jelen", 2);
        PlanItem("Jelen evropský", "laň", 3);
        PlanItem("Daněk skvrnitý", "daněk", 1);
        PlanItem("Zajíc polní", "všechny", 25);
        PlanItem("Bažant obecný", "kohout", 25);
        PlanItem("Kachna divoká", "všechny", 12);
        PlanItem("Liška obecná", "všechny", 10);

        if (!db.HuntPlans.IgnoreQueryFilters().Any(p => p.TenantId == tenantId && p.YearFrom == planYear))
        {
            var plan = new HuntPlan
            {
                TenantId = tenantId, YearFrom = planYear, Status = PlanStatus.Agreed, HolderSentOn = new DateOnly(planYear, 4, 10),
                Opinion = HolderOpinion.Agree, SubmittedOn = new DateOnly(planYear, 4, 22), Attachments = 2,
                Note = "Testovací plán (vymyšlené hodnoty).",
            };
            db.HuntPlans.Add(plan);
            var lines = new List<HuntPlanLine>();
            void Line(string species, string cat, int ageClass, decimal? kop, int? counted, int? target, int? approved, int? last, int? reported, int? release = null, int? min = null, int? norm = null)
            {
                if (G(species, cat) is not { } g) return;
                lines.Add(new HuntPlanLine
                {
                    TenantId = tenantId, PlanId = plan.Id, GameId = g.Id, AgeClass = ageClass, Kop = kop, Counted = counted, Target = target,
                    Approved = approved, LastYearHunt = last, ReportedLast = reported, Release = release, Min = min, Norm = norm,
                });
            }
            Line("Srnec obecný", "srnec", 1, null, 18, 16, 3, 4, 4, min: 60, norm: 90);
            Line("Srnec obecný", "srnec", 2, null, 12, 12, 3, 4, 4);
            Line("Srnec obecný", "srnec", 3, null, 8, 8, 2, 3, 3);
            Line("Srnec obecný", "srna", 0, 1.0m, 45, 40, 8, 9, 9);
            Line("Srnec obecný", "zvěř do 2 let věku", 0, null, 0, 0, 12, 14, 14);
            Line("Prase divoké", "samec", 0, null, 20, 10, 8, 6, 6, min: 20, norm: 60);
            Line("Prase divoké", "samice", 0, 3.5m, 24, 12, 8, 8, 8);
            Line("Prase divoké", "zvěř do 2 let věku", 0, null, 0, 0, 25, 20, 20);
            Line("Jelen evropský", "jelen", 2, null, 3, 3, 1, 1, 1);
            Line("Jelen evropský", "laň", 0, 0.75m, 8, 7, 3, 2, 2);
            Line("Jelen evropský", "zvěř do 2 let věku", 0, null, 0, 0, 2, 2, 2);
            Line("Zajíc polní", "všechny", 0, 0.6m, 118, 100, 25, 30, 30, min: 50, norm: 150);
            Line("Bažant obecný", "kohout", 0, null, 40, 35, 25, 28, 28, release: 30);
            Line("Bažant obecný", "slepice", 0, 0.8m, 55, 50, 0, 0, 0, release: 40);
            Line("Kachna divoká", "všechny", 0, null, 60, 50, 12, 12, 12);
            Line("Holub hřivnáč", "všechny", 0, null, 40, 30, 12, 10, 10);
            Line("Husa polní", "všechny", 0, null, 25, 20, 4, 3, 3);
            var byId = seasons.ToDictionary(s => s.Id);
            foreach (var form in new[] { 1, 2, 3 })
            {
                var part = lines.Where(l => byId.TryGetValue(l.GameId, out var g) && PlanForms.FormFor(g) == form).ToList();
                PlanMath.Recalculate(part, form, byId);
            }
            db.HuntPlanLines.AddRange(lines);
        }

        // ---------- Sčítání ----------
        void Count(int year, CountType type, string species, int count, string method)
        {
            if (Any(species) is not { } g) return;
            db.GameCounts.Add(new GameCount { TenantId = tenantId, Year = year, Type = type, GameId = g.Id, Count = count, Method = method });
        }
        foreach (var y in new[] { today.Year - 1, today.Year })
        {
            var f = y == today.Year ? 1.0 : 0.93;
            Count(y, CountType.Spring, "Srnec obecný", (int)(92 * f), "Sčítání z posedů a ze stanovišť");
            Count(y, CountType.Spring, "Prase divoké", (int)(55 * f), "Odhad podle stop a škod");
            Count(y, CountType.Spring, "Jelen evropský", (int)(12 * f), "Sčítání na krmelcích");
            Count(y, CountType.Spring, "Daněk skvrnitý", (int)(14 * f), "Sčítání na krmelcích");
            Count(y, CountType.Spring, "Zajíc polní", (int)(118 * f), "Večerní tahy reflektorem");
            Count(y, CountType.Spring, "Bažant obecný", (int)(96 * f), "Sčítání kohoutů na tokaništích");
            Count(y, CountType.Spring, "Kachna divoká", (int)(60 * f), "Sčítání na rybníku Dírná");
            Count(y, CountType.Spring, "Liška obecná", (int)(14 * f), "Odhad podle nor");
            Count(y, CountType.Census, "Srnec obecný", (int)(88 * f), "Kontrolní sčítání OSSM");
            Count(y, CountType.Autumn, "Srnec obecný", (int)(120 * f), "Podzimní odhad po odrůstání mláďat");
        }

        // ---------- Škody, nálezy, krmení ----------
        var dmg1 = Spot(); var dmg2 = Spot(); var dmg3 = Spot();
        db.Damages.AddRange(
            new DamageClaim { TenantId = tenantId, Date = Past(8, 12), OwnerName = "Zemědělské družstvo Třebějice", CadastralArea = "Třebějice", ParcelNumber = "412/3", Crop = "Kukuřice", SpeciesName = "Prase divoké", AreaHa = 0.8m, Amount = 18500m, Status = DamageStatus.Settled, Latitude = dmg1.Lat, Longitude = dmg1.Lon, Note = "Odsouhlaseno, uhrazeno." },
            new DamageClaim { TenantId = tenantId, Date = Past(9, 3), OwnerName = "Jan Beran", CadastralArea = "Závsí", ParcelNumber = "88/1", Crop = "Pšenice", SpeciesName = "Prase divoké", AreaHa = 1.5m, Amount = 31200m, Status = DamageStatus.Inspected, Latitude = dmg2.Lat, Longitude = dmg2.Lon },
            new DamageClaim { TenantId = tenantId, Date = Past(11, 18), OwnerName = "Agro Lžín s.r.o.", CadastralArea = "Lžín", ParcelNumber = "301/7", Crop = "Řepka ozimá", SpeciesName = "Zajíc polní", AreaHa = 0.4m, Amount = 6400m, Status = DamageStatus.New, Latitude = dmg3.Lat, Longitude = dmg3.Lon },
            new DamageClaim { TenantId = tenantId, Date = Past(10, 7), OwnerName = "Marie Dvořáková", CadastralArea = "Dírná", ParcelNumber = "57", Crop = "Louka", SpeciesName = "Jelen evropský", AreaHa = 0.6m, Amount = 4000m, Status = DamageStatus.Rejected, Note = "Škoda neprokázána." });

        void Found(string species, string cat, int m, int d, FoundCause cause, bool vet, string? note = null)
        {
            if (G(species, cat) is not { } g && (g = Any(species)!) is null) return;
            var spot = Spot();
            db.FoundGame.Add(new FoundGameRecord
            {
                TenantId = tenantId, Date = Past(m, d), GameId = g.Id, Cause = cause, ReportedToVet = vet, Note = note,
                MemberId = hunters[rnd.Next(hunters.Count)].Id,
                Latitude = spot.Lat, Longitude = spot.Lon,
            });
        }
        Found("Srnec obecný", "srna", 6, 2, FoundCause.Traffic, false, "Silnice Soběslav – Třebějice");
        Found("Prase divoké", "samice", 8, 22, FoundCause.Unknown, true, "Nahlášeno veterinární správě, odběr vzorku.");
        Found("Zajíc polní", "všechny", 7, 9, FoundCause.Predator, false);
        Found("Srnec obecný", "zvěř do 2 let věku", 2, 14, FoundCause.Weather, false, "Po sněhové kalamitě.");

        var feedPoints = new[] { feeder1, feeder2, salt1, salt2, field1, seatCreek };
        var feedKinds = new[] { FeedType.Corn, FeedType.Hay, FeedType.Pellets, FeedType.Salt, FeedType.Beet, FeedType.Corn };
        for (var i = 0; i < 12; i++)
        {
            var pt = feedPoints[i % feedPoints.Length];
            db.Feedings.Add(new FeedingRecord
            {
                TenantId = tenantId, Date = today.AddDays(-5 - i * 9), PointId = pt.Id,
                Feed = pt.Type == PointType.SaltLick ? FeedType.Salt : feedKinds[i % feedKinds.Length],
                QuantityKg = pt.Type == PointType.SaltLick ? 5 : 20 + (i % 4) * 15,
                MemberId = hunters[i % hunters.Count].Id,
            });
        }

        // ---------- Brigády a pokladna ----------
        var brigadeEvents = events.Where(x => x.E.Type == EventType.Brigade && x.E.Start < DateTime.Now).Select(x => x.E).ToList();
        foreach (var m in members.Where(m => Policies.IsFullMember(m.Role) || m.Role is MemberRole.Beater or MemberRole.Candidate))
        {
            var hours = 0m;
            foreach (var ev in brigadeEvents)
            {
                var h = 4m + (m.FullName.Length % 3);
                db.Brigades.Add(new BrigadeEntry { TenantId = tenantId, Date = DateOnly.FromDateTime(ev.Start), MemberId = m.Id, Hours = h, Description = ev.Title, EventId = ev.Id });
                hours += h;
            }
            if (m.Hunts) { db.Brigades.Add(new BrigadeEntry { TenantId = tenantId, Date = today.AddDays(-80), MemberId = m.Id, Hours = 3, Description = "Sekání políčka pro zvěř" }); hours += 3; }
            m.BrigadeHours = hours;
        }

        var doc = 0;
        void Led(int daysAgo, LedgerKind kind, LedgerCategory cat, decimal amount, string text, Member? who = null)
        {
            doc++;
            db.Ledger.Add(new LedgerEntry { TenantId = tenantId, Date = today.AddDays(-daysAgo), Kind = kind, Category = cat, Amount = amount, MemberId = who?.Id, DocumentNumber = $"TST-{today.Year}-{doc:000}", Description = text });
        }
        foreach (var m in members.Where(m => m.FeePaid && Policies.PaysFee(m.Role)))
            Led(200 + m.FullName.Length, LedgerKind.Income, LedgerCategory.Fee, 1500m, "Členský příspěvek", m);
        Led(180, LedgerKind.Expense, LedgerCategory.Lease, 38000m, "Nájem honebních pozemků");
        Led(160, LedgerKind.Expense, LedgerCategory.Insurance, 7800m, "Pojištění odpovědnosti spolku");
        Led(120, LedgerKind.Expense, LedgerCategory.Feed, 12400m, "Kukuřice a granule na zimní přikrmování");
        Led(95, LedgerKind.Expense, LedgerCategory.Equipment, 9650m, "Materiál na opravu posedů");
        Led(70, LedgerKind.Expense, LedgerCategory.Damage, 18500m, "Náhrada škody – Zemědělské družstvo Třebějice");
        Led(40, LedgerKind.Income, LedgerCategory.Event, 6400m, "Prodej zvěřiny po naháňce");
        Led(12, LedgerKind.Income, LedgerCategory.Other, 3000m, "Povolenky pro hosty");

        // ---------- Nástěnka, dokumenty, povolenky ----------
        db.Announcements.AddRange(
            new Announcement { TenantId = tenantId, Title = "Poslední leč 2. ledna", Body = "Sraz v Hostinci U Lípy ve 14.00. Prosíme o potvrzení účasti v aplikaci.", PublishedOn = today.AddDays(-2), Pinned = true, AuthorMemberId = hospodar.Id },
            new Announcement { TenantId = tenantId, Title = "Plomby na příští rok", Body = "Nové plomby vydáme na členské schůzi. Staré vraťte v kompletní sadě.", PublishedOn = today.AddDays(-10), ExpiresOn = today.AddDays(40), AuthorMemberId = hospodar.Id },
            new Announcement { TenantId = tenantId, Title = "Pozor na nákazu – hlášení nálezů", Body = "Každý nález uhynulého kusu černé zvěře ihned hlaste hospodáři.", PublishedOn = today.AddDays(-30), AuthorMemberId = hospodar.Id },
            new Announcement { TenantId = tenantId, Title = "Brigáda proběhla (starší oznámení)", Body = "Děkujeme všem za pomoc.", PublishedOn = today.AddDays(-140), ExpiresOn = today.AddDays(-100), AuthorMemberId = hospodar.Id });

        db.Documents.AddRange(
            new DocumentLink { TenantId = tenantId, Title = "Stanovy spolku", Category = DocumentCategory.Statutes, Url = "https://example.com/dokumenty/stanovy.pdf" },
            new DocumentLink { TenantId = tenantId, Title = "Zápis z členské schůze", Category = DocumentCategory.Minutes, Url = "https://example.com/dokumenty/zapis.pdf" },
            new DocumentLink { TenantId = tenantId, Title = "Rozhodnutí o uznání honitby", Category = DocumentCategory.Permit, Url = "https://example.com/dokumenty/rozhodnuti.pdf", ValidTo = today.AddYears(6) },
            new DocumentLink { TenantId = tenantId, Title = "Plán chovu a lovu", Category = DocumentCategory.Plan, Url = "https://example.com/dokumenty/plan.pdf" },
            new DocumentLink { TenantId = tenantId, Title = "Pojistná smlouva", Category = DocumentCategory.Insurance, Url = "https://example.com/dokumenty/pojisteni.pdf", ValidTo = today.AddDays(25), Note = "Blíží se konec platnosti." });

        db.GuestPermits.AddRange(
            new GuestPermit { TenantId = tenantId, GuestName = "Roman Fiala", GuestContact = "roman.fiala" + EmailDomain, ValidFrom = today.AddDays(-30), ValidTo = today.AddDays(-30), Scope = "Hon na zajíce", Fee = 800m, Paid = true, IssuedByMemberId = hospodar.Id },
            new GuestPermit { TenantId = tenantId, GuestName = "Petra Nováková", GuestContact = "petra.novakova" + EmailDomain, ValidFrom = today.AddDays(16), ValidTo = today.AddDays(16), Scope = "Naháňka na prasata", Fee = 1200m, Paid = false, IssuedByMemberId = hospodar.Id },
            new GuestPermit { TenantId = tenantId, GuestName = "Hans Müller", GuestContact = "+49 170 0000000", ValidFrom = today.AddDays(23), ValidTo = today.AddDays(24), Scope = "Lov lišky", Fee = 2000m, Paid = true, IssuedByMemberId = hospodar.Id, Note = "Host z Německa." });

        // ---------- Leče ----------
        void LecArea(string name, double dLon, double dLat, double field, double forest, double water)
        {
            var w = 0.006; var h = 0.0035;
            var x0 = lon0 + dLon; var y0 = lat0 + dLat;
            if (boundary is not null)
            {
                // Obdélník zmenšíme podle velikosti honitby a hledáme umístění, kde celý (mřížka 5×5 bodů) leží uvnitř; když nevyjde, zmenšujeme dál.
                w = Math.Min(w, (boundary.MaxLon - boundary.MinLon) / 6); h = Math.Min(h, (boundary.MaxLat - boundary.MinLat) / 6);
                bool Fits(double sx, double sy, double ww, double hh)
                {
                    for (var a = 0; a <= 4; a++)
                        for (var b = 0; b <= 4; b++)
                            if (!boundary.Contains(sx + ww * a / 4, sy + hh * b / 4)) return false;
                    return true;
                }
                for (var shrink = 0; shrink < 6; shrink++)
                {
                    var found = false;
                    for (var i = 0; i < 1500 && !found; i++)
                    {
                        var sx = boundary.MinLon + rnd.NextDouble() * (boundary.MaxLon - boundary.MinLon - w);
                        var sy = boundary.MinLat + rnd.NextDouble() * (boundary.MaxLat - boundary.MinLat - h);
                        if (Fits(sx, sy, w, h)) { x0 = sx; y0 = sy; found = true; }
                    }
                    if (found) break;
                    w /= 2; h /= 2;
                }
            }
            var ring = new (double, double)[] { (x0, y0), (x0 + w, y0), (x0 + w, y0 + h), (x0, y0 + h), (x0, y0) };
            var json = "{\"type\":\"Polygon\",\"coordinates\":[[" + string.Join(",", ring.Select(p => FormattableString.Invariant($"[{p.Item1:0.#####},{p.Item2:0.#####}]"))) + "]]}";
            db.Lece.Add(new Lec { TenantId = tenantId, Name = name, PolygonGeoJson = json, AreaHa = Math.Round(GeoArea.Hectares(json), 1), FieldPercent = field, ForestPercent = forest, WaterPercent = water, OtherPercent = 100 - field - forest - water });
        }
        LecArea("Leč Závsí – les", -0.012, 0.002, 5, 85, 0);
        LecArea("Leč Lžín – pole", 0.004, -0.007, 80, 10, 5);

        db.SaveChanges();
        return new(true, $"Doplněno: {members.Count} členů, {events.Count} akcí, {harvests.Count} úlovků, plomby, plán chovu a lovu, sčítání, škody, nálezy, krmení, pokladna, nástěnka, dokumenty, povolenky a leče.");
    }

    // Kategorie z názvu řádku: první část před čárkou (např. „srnec, I., II., III. věková třída“ → „srnec“).
    private static string CatKey(string? ageSex) => (ageSex ?? "").Split(',')[0].Trim();

    /// <summary>Hranice honitby z GeoJSONu (Polygon i MultiPolygon, včetně děr): bod je uvnitř, když leží v lichém počtu obrysů.</summary>
    private sealed class SeedBoundary
    {
        private readonly List<List<(double Lon, double Lat)>> _rings = [];
        public double MinLon = double.MaxValue, MaxLon = double.MinValue, MinLat = double.MaxValue, MaxLat = double.MinValue;

        public static SeedBoundary? Parse(string? geoJson)
        {
            if (string.IsNullOrWhiteSpace(geoJson)) return null;
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(geoJson);
                var root = doc.RootElement;
                if (!root.TryGetProperty("type", out var type) || !root.TryGetProperty("coordinates", out var coords)) return null;
                var result = new SeedBoundary();
                switch (type.GetString())
                {
                    case "Polygon": result.AddPolygon(coords); break;
                    case "MultiPolygon": foreach (var polygon in coords.EnumerateArray()) result.AddPolygon(polygon); break;
                    default: return null;
                }
                return result._rings.Count > 0 && result.MaxLon > result.MinLon && result.MaxLat > result.MinLat ? result : null;
            }
            catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidOperationException or FormatException or KeyNotFoundException)
            {
                return null;
            }
        }

        private void AddPolygon(System.Text.Json.JsonElement rings)
        {
            foreach (var ringElement in rings.EnumerateArray())
            {
                var ring = new List<(double, double)>();
                foreach (var p in ringElement.EnumerateArray())
                {
                    var lon = p[0].GetDouble(); var lat = p[1].GetDouble();
                    ring.Add((lon, lat));
                    MinLon = Math.Min(MinLon, lon); MaxLon = Math.Max(MaxLon, lon);
                    MinLat = Math.Min(MinLat, lat); MaxLat = Math.Max(MaxLat, lat);
                }
                if (ring.Count >= 3) _rings.Add(ring);
            }
        }

        public bool Contains(double lon, double lat)
        {
            var inside = false;
            foreach (var ring in _rings)
            {
                for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
                {
                    var (xi, yi) = ring[i]; var (xj, yj) = ring[j];
                    if ((yi > lat) != (yj > lat) && lon < (xj - xi) * (lat - yi) / (yj - yi) + xi) inside = !inside;
                }
            }
            return inside;
        }
    }
}
