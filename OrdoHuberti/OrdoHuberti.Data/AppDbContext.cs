using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using OrdoHuberti.Shared.Models;

namespace OrdoHuberti.Data;

public sealed class OrdoDataOptions
{
    /// <summary>Cesta k souboru SQLite databáze.</summary>
    public string DatabasePath { get; set; } = "ordohuberti.db";

    /// <summary>Režim žurnálu SQLite (WAL, DELETE, TRUNCATE, PERSIST); prázdný = výchozí chování EF Core.</summary>
    public string? JournalMode { get; set; }

    /// <summary>Při prázdné databázi vloží ukázková data.</summary>
    public bool SeedDemoData { get; set; }

    /// <summary>Při prázdné databázi založí výchozí spolek (server). Mobil spolek získá synchronizací.</summary>
    public bool CreateDefaultTenant { get; set; } = true;

    /// <summary>E-mail majitele; čistá honitba MS Karvánek se založí s jeho účtem člena (kopie z výchozí honitby). Bez něj se založí jen s hospodářem Vladislavem Dvořákem.</summary>
    public string? OwnerEmail { get; set; }

    /// <summary>
    /// Zařízení se synchronizací: změněný řádek si ponechá čas verze, ze které vycházel,
    /// aby server poznal souběžnou úpravu. Server čas změny vždy přepisuje.
    /// </summary>
    public bool ClientMode { get; set; }
}

public class SyncStateEntry
{
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
}

public class AppDbContext : DbContext
{
    private readonly OrdoDataOptions _settings;

    public AppDbContext(DbContextOptions<AppDbContext> options, OrdoDataOptions? settings = null) : base(options)
    {
        _settings = settings ?? new OrdoDataOptions();
    }

    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<HuntingGround> Grounds => Set<HuntingGround>();
    public DbSet<Member> Members => Set<Member>();
    public DbSet<HuntEvent> Events => Set<HuntEvent>();
    public DbSet<HarvestPlanItem> PlanItems => Set<HarvestPlanItem>();
    public DbSet<HarvestRecord> Records => Set<HarvestRecord>();
    public DbSet<PointOfInterest> Points => Set<PointOfInterest>();
    public DbSet<Announcement> Announcements => Set<Announcement>();
    public DbSet<DocumentLink> Documents => Set<DocumentLink>();
    public DbSet<BrigadeEntry> Brigades => Set<BrigadeEntry>();
    public DbSet<LedgerEntry> Ledger => Set<LedgerEntry>();
    public DbSet<FeedingRecord> Feedings => Set<FeedingRecord>();
    public DbSet<GameTag> GameTags => Set<GameTag>();
    public DbSet<HarvestReport> HarvestReports => Set<HarvestReport>();
    public DbSet<DamageClaim> Damages => Set<DamageClaim>();
    public DbSet<GameCount> GameCounts => Set<GameCount>();
    public DbSet<FoundGameRecord> FoundGame => Set<FoundGameRecord>();
    public DbSet<GuestPermit> GuestPermits => Set<GuestPermit>();
    public DbSet<VisitorEntry> Visitors => Set<VisitorEntry>();
    public DbSet<PointReservation> PointReservations => Set<PointReservation>();
    public DbSet<HarvestPhoto> HarvestPhotos => Set<HarvestPhoto>();
    public DbSet<GameSeason> GameSeasons => Set<GameSeason>();
    public DbSet<LookupLabel> LookupLabels => Set<LookupLabel>();
    public DbSet<MeetingPlace> MeetingPlaces => Set<MeetingPlace>();
    public DbSet<Lec> Lece => Set<Lec>();
    public DbSet<PlanParameter> PlanParameters => Set<PlanParameter>();
    public DbSet<HuntPlan> HuntPlans => Set<HuntPlan>();
    public DbSet<HuntPlanLine> HuntPlanLines => Set<HuntPlanLine>();
    public DbSet<MemberLocation> MemberLocations => Set<MemberLocation>();
    public DbSet<LocationTrackPoint> LocationTrackPoints => Set<LocationTrackPoint>();
    public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();
    public DbSet<HuntSession> HuntSessions => Set<HuntSession>();
    public DbSet<IsdsAccount> IsdsAccounts => Set<IsdsAccount>();
    public DbSet<IsdsSentMessage> IsdsSentMessages => Set<IsdsSentMessage>();
    public DbSet<MemberPreference> MemberPreferences => Set<MemberPreference>();
    public DbSet<MessageLog> MessageLogs => Set<MessageLog>();
    public DbSet<SyncStateEntry> SyncState => Set<SyncStateEntry>();

    public bool ClientMode => _settings.ClientMode;

    /// <summary>Vypíná automatické razítkování změn (používá synchronizace při přebírání dat).</summary>
    public bool TrackChanges { get; set; } = true;

    private static readonly ValueConverter<DateTime, DateTime> UtcConverter = new(
        v => v.Kind == DateTimeKind.Local ? v.ToUniversalTime() : v,
        v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

    private static readonly ValueConverter<DateTime?, DateTime?> UtcNullableConverter = new(
        v => v.HasValue && v.Value.Kind == DateTimeKind.Local ? v.Value.ToUniversalTime() : v,
        v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : v);

    protected override void OnModelCreating(ModelBuilder b)
    {
        ConfigureTenantEntity<HuntingGround>(b);
        ConfigureTenantEntity<Member>(b);
        ConfigureTenantEntity<HuntEvent>(b);
        ConfigureTenantEntity<HarvestPlanItem>(b);
        ConfigureTenantEntity<HarvestRecord>(b);
        ConfigureTenantEntity<PointOfInterest>(b);
        ConfigureModules(b);

        b.Entity<Tenant>().Property(t => t.Name).HasMaxLength(200);
        b.Entity<Tenant>().Property(t => t.UpdatedAt).HasConversion(UtcConverter);
        b.Entity<Member>().Property(m => m.FullName).HasMaxLength(200);
        b.Entity<HuntEvent>().Property(e => e.Title).HasMaxLength(200);
        b.Entity<PointOfInterest>().Property(p => p.Name).HasMaxLength(200);

        b.Entity<HuntEvent>().OwnsMany(e => e.Attendances, a =>
        {
            a.ToTable("EventAttendances");
            a.WithOwner().HasForeignKey("HuntEventId");
            a.HasKey("HuntEventId", nameof(Attendance.MemberId));
            a.Property(x => x.UpdatedAt).HasConversion(UtcConverter);
            a.HasOne<Member>().WithMany().HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<HarvestPlanItem>().HasIndex(p => new { p.TenantId, p.Year, p.GameId }).IsUnique();
        b.Entity<HarvestRecord>().HasIndex(r => new { r.TenantId, r.Date });
        b.Entity<HarvestRecord>().HasOne<Member>().WithMany().HasForeignKey(r => r.MemberId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<HuntEvent>().HasIndex(e => new { e.TenantId, e.Start });

        b.Entity<SyncStateEntry>().HasKey(s => s.Key);
    }

    /// <summary>Tabulky dalších modulů (schéma viz docs\databaze.md).</summary>
    private static void ConfigureModules(ModelBuilder b)
    {
        ConfigureTenantEntity<Announcement>(b);
        ConfigureTenantEntity<DocumentLink>(b);
        ConfigureTenantEntity<BrigadeEntry>(b);
        ConfigureTenantEntity<LedgerEntry>(b);
        ConfigureTenantEntity<FeedingRecord>(b);
        ConfigureTenantEntity<GameTag>(b);
        ConfigureTenantEntity<HarvestReport>(b);
        b.Entity<HarvestReport>().HasOne<Member>().WithMany().HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<HarvestReport>().HasIndex(x => new { x.TenantId, x.Status });
        ConfigureTenantEntity<DamageClaim>(b);
        ConfigureTenantEntity<GameCount>(b);
        ConfigureTenantEntity<FoundGameRecord>(b);
        ConfigureTenantEntity<GuestPermit>(b);
        ConfigureTenantEntity<VisitorEntry>(b);
        b.Entity<VisitorEntry>().Property(x => x.VisitorName).HasMaxLength(200);
        b.Entity<VisitorEntry>().HasOne<Member>().WithMany().HasForeignKey(x => x.HostMemberId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<VisitorEntry>().HasIndex(x => new { x.TenantId, x.Date });
        ConfigureTenantEntity<HarvestPhoto>(b);
        b.Entity<HarvestPhoto>().Property(x => x.ContentType).HasMaxLength(100);
        b.Entity<HarvestPhoto>().Property(x => x.TakenAt).HasConversion(UtcConverter);
        b.Entity<HarvestPhoto>().HasOne<HarvestRecord>().WithMany().HasForeignKey(x => x.HarvestRecordId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<HarvestPhoto>().HasIndex(x => new { x.TenantId, x.HarvestRecordId });
        ConfigureTenantEntity<PointReservation>(b);
        b.Entity<PointReservation>().HasOne<Member>().WithMany().HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<PointReservation>().HasOne<PointOfInterest>().WithMany().HasForeignKey(x => x.PointId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<PointReservation>().HasIndex(x => new { x.TenantId, x.PointId, x.Date });
        ConfigureTenantEntity<GameSeason>(b);
        ConfigureTenantEntity<LookupLabel>(b);
        ConfigureTenantEntity<MeetingPlace>(b);
        b.Entity<MeetingPlace>().Property(x => x.Name).HasMaxLength(200);
        ConfigureTenantEntity<Lec>(b);
        b.Entity<Lec>().Property(x => x.Name).HasMaxLength(200);
        ConfigureTenantEntity<PlanParameter>(b);
        b.Entity<PlanParameter>().Property(x => x.Code).HasMaxLength(100);
        b.Entity<PlanParameter>().Property(x => x.Name).HasMaxLength(300);
        b.Entity<PlanParameter>().Ignore(x => x.ValueText);
        b.Entity<PlanParameter>().HasIndex(x => new { x.TenantId, x.Code });
        ConfigureTenantEntity<HuntPlan>(b);
        b.Entity<HuntPlan>().Ignore(x => x.YearText);
        b.Entity<HuntPlan>().HasIndex(x => new { x.TenantId, x.YearFrom });
        ConfigureTenantEntity<HuntPlanLine>(b);
        b.Entity<HuntPlanLine>().HasIndex(x => new { x.TenantId, x.PlanId });

        b.Entity<Announcement>().Property(x => x.Title).HasMaxLength(200);
        b.Entity<DocumentLink>().Property(x => x.Title).HasMaxLength(200);
        b.Entity<DamageClaim>().Property(x => x.OwnerName).HasMaxLength(200);
        b.Entity<GuestPermit>().Property(x => x.GuestName).HasMaxLength(200);

        b.Entity<Announcement>().HasOne<Member>().WithMany().HasForeignKey(x => x.AuthorMemberId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<BrigadeEntry>().HasOne<Member>().WithMany().HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<BrigadeEntry>().HasOne<HuntEvent>().WithMany().HasForeignKey(x => x.EventId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<LedgerEntry>().HasOne<Member>().WithMany().HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<FeedingRecord>().HasOne<Member>().WithMany().HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<GameTag>().HasOne<Member>().WithMany().HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<FeedingRecord>().HasOne<PointOfInterest>().WithMany().HasForeignKey(x => x.PointId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<FoundGameRecord>().HasOne<Member>().WithMany().HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<GuestPermit>().HasOne<Member>().WithMany().HasForeignKey(x => x.IssuedByMemberId).OnDelete(DeleteBehavior.SetNull);

        b.Entity<BrigadeEntry>().HasIndex(x => new { x.TenantId, x.Date });
        b.Entity<LedgerEntry>().HasIndex(x => new { x.TenantId, x.Date });
        b.Entity<FeedingRecord>().HasIndex(x => new { x.TenantId, x.Date });
        b.Entity<GameTag>().HasIndex(x => new { x.TenantId, x.Year, x.Number });
        b.Entity<DamageClaim>().HasIndex(x => new { x.TenantId, x.Date });
        b.Entity<FoundGameRecord>().HasIndex(x => new { x.TenantId, x.Date });
        b.Entity<GameCount>().HasIndex(x => new { x.TenantId, x.Year, x.Type });
        b.Entity<GuestPermit>().HasIndex(x => new { x.TenantId, x.ValidTo });

        b.Entity<GameSeason>().Property(x => x.Category).HasMaxLength(200);
        b.Entity<GameSeason>().Property(x => x.SpeciesName).HasMaxLength(200);
        b.Entity<GameSeason>().Property(x => x.AgeSexCategory).HasMaxLength(200);
        b.Entity<GameSeason>().Property(x => x.ShortName).HasMaxLength(200);
        b.Entity<GameSeason>().Ignore(x => x.LawName);
        b.Entity<GameSeason>().Ignore(x => x.CategoryText);
        b.Entity<GameSeason>().Ignore(x => x.DisplayName);
        b.Entity<DamageClaim>().Property(x => x.SpeciesName).HasMaxLength(200);
        b.Entity<GameSeason>().HasIndex(x => new { x.TenantId, x.Category });
        b.Entity<LookupLabel>().Property(x => x.Kind).HasMaxLength(100);
        b.Entity<LookupLabel>().Property(x => x.Label).HasMaxLength(200);
        b.Entity<LookupLabel>().HasIndex(x => new { x.TenantId, x.Kind, x.Code }).IsUnique();

        // Trasa a zprávy z honu; nesynchronizují se.
        b.Entity<LocationTrackPoint>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.TenantId, x.MemberId, x.At });
            e.Property(x => x.At).HasConversion(UtcConverter);
        });

        b.Entity<HuntSession>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.TenantId, x.StartedAt });
            e.Property(x => x.Title).HasMaxLength(200);
            e.Property(x => x.StartedAt).HasConversion(UtcConverter);
            e.Property(x => x.EndedAt).HasConversion(UtcNullableConverter);
        });

        // Datová schránka: přístup a odeslané zprávy; nesynchronizují se.
        b.Entity<IsdsAccount>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.TenantId).IsUnique();
            e.Property(x => x.Login).HasMaxLength(100);
            e.Property(x => x.OwnBoxId).HasMaxLength(10);
            e.Property(x => x.DefaultRecipientBoxId).HasMaxLength(10);
            e.Property(x => x.UpdatedAt).HasConversion(UtcConverter);
            e.Property(x => x.LastTestAt).HasConversion(UtcNullableConverter);
        });

        b.Entity<IsdsSentMessage>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.TenantId, x.SentAt });
            e.Property(x => x.MessageId).HasMaxLength(30);
            e.Property(x => x.RecipientBoxId).HasMaxLength(10);
            e.Property(x => x.Subject).HasMaxLength(255);
            e.Property(x => x.SentAt).HasConversion(UtcConverter);
        });

        // Osobní nastavení člena (komunikační preference); nesynchronizuje se.
        b.Entity<MemberPreference>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.TenantId, x.MemberId }).IsUnique();
            e.Property(x => x.WhatsAppNumber).HasMaxLength(20);
            e.Property(x => x.SignalNumber).HasMaxLength(20);
            e.Property(x => x.MessengerUser).HasMaxLength(50);
            e.Property(x => x.TelegramLinkCode).HasMaxLength(40);
            e.HasIndex(x => x.TelegramLinkCode);
            e.Property(x => x.TelegramLinkedAt).HasConversion(UtcNullableConverter);
            e.Property(x => x.UpdatedAt).HasConversion(UtcConverter);
        });

        // Záznam o hromadných zprávách členům (jen web, nesynchronizuje se).
        b.Entity<MessageLog>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.TenantId, x.CreatedAt });
            e.HasIndex(x => x.BatchId);
            e.Property(x => x.Subject).HasMaxLength(200);
            e.Property(x => x.Detail).HasMaxLength(300);
            e.Property(x => x.CreatedAt).HasConversion(UtcConverter);
        });

        b.Entity<ChatMessage>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.TenantId, x.SentAt });
            e.Property(x => x.Text).HasMaxLength(500);
            e.Property(x => x.SentAt).HasConversion(UtcConverter);
        });

        // Poslední poloha člena na mapě honitby; nesynchronizuje se a nemá časové razítko verze.
        b.Entity<MemberLocation>(e =>
        {
            e.HasKey(x => x.MemberId);
            e.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Member>().WithMany().HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.TenantId);
            e.Property(x => x.UpdatedAt).HasConversion(UtcConverter);
        });
    }

    private static void ConfigureTenantEntity<T>(ModelBuilder b) where T : TenantEntity
    {
        var e = b.Entity<T>();
        e.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Cascade);
        e.HasIndex(x => x.TenantId);
        e.HasIndex(x => new { x.TenantId, x.UpdatedAt });
        e.Property(x => x.UpdatedAt).HasConversion(UtcConverter);
        e.HasQueryFilter(x => !x.IsDeleted);

        // Řádek změněný na zařízení a ještě neodeslaný na server.
        e.Property<bool>("IsDirty");
    }

    /// <summary>Označí entitu jako změněnou, i když se změnila jen její vlastněná kolekce.</summary>
    public void MarkChanged(TenantEntity entity)
    {
        Entry(entity).Property<bool>("IsDirty").CurrentValue = true;
        if (!ClientMode) entity.UpdatedAt = DateTime.UtcNow;
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        Stamp();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        Stamp();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void Stamp()
    {
        if (!TrackChanges) return;
        var now = DateTime.UtcNow;
        foreach (var entry in ChangeTracker.Entries<TenantEntity>().ToList())
        {
            if (entry.State == EntityState.Added)
            {
                entry.Entity.UpdatedAt = now;
                entry.Property<bool>("IsDirty").CurrentValue = true;
            }
            else if (entry.State == EntityState.Modified)
            {
                if (!ClientMode) entry.Entity.UpdatedAt = now;
                entry.Property<bool>("IsDirty").CurrentValue = true;
            }
        }
    }
}

/// <summary>Používá jen nástroj dotnet ef při vytváření migrací.</summary>
public sealed class DesignTimeDbContextFactory : Microsoft.EntityFrameworkCore.Design.IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=design.db").Options);
}
