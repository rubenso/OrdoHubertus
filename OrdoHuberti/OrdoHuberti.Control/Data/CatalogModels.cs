using Microsoft.EntityFrameworkCore;

namespace OrdoHuberti.Control.Data;

public enum CatalogAdminStatus { Missing = 0, Resolved = 1 }

/// <summary>
/// Katalog honiteb ČR (zdroj NLI/ÚHÚL WFS, správní zařazení ČÚZK RUIAN). Souřadnice jsou v EPSG:4326.
/// Hranice je v samostatné tabulce, aby seznam zůstal rychlý.
/// </summary>
public class HonitbaCatalogEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    /// <summary>Kód honitby bez předpony CZ (např. 3110110052). Klíč pro opakovaný import.</summary>
    public string UhulCode { get; set; } = "";
    public string Name { get; set; } = "";
    public double AreaHa { get; set; }

    // Texty ukládáme tak, jak přišly (včetně případně chybného kódování zdroje).
    public string? OwnerType { get; set; }
    public string? UserType { get; set; }
    public string? HolderRaw { get; set; }
    public string? UserRaw { get; set; }
    public string? UserIco { get; set; }
    public string? UserFirstName { get; set; }
    public string? UserLastName { get; set; }

    /// <summary>Vnitřní bod polygonu (leží uvnitř plochy), ne těžiště.</summary>
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public double MinLon { get; set; }
    public double MinLat { get; set; }
    public double MaxLon { get; set; }
    public double MaxLat { get; set; }
    public int SuggestedZoom { get; set; }

    public int? RegionCode { get; set; }
    public string? Region { get; set; }
    public int? DistrictCode { get; set; }
    public string? District { get; set; }
    public int? OrpCode { get; set; }
    public string? Orp { get; set; }
    public int? MunicipalityCode { get; set; }
    public string? Municipality { get; set; }
    public CatalogAdminStatus AdminStatus { get; set; }
    public string? AdminSource { get; set; }
    public DateTime? AdminResolvedAt { get; set; }

    public string Source { get; set; } = "NLI/ÚHÚL";
    public DateTime SourceDate { get; set; }
    public string? SourceVersion { get; set; }
}

public class HonitbaCatalogBoundary
{
    public Guid EntryId { get; set; }
    /// <summary>Zjednodušená geometrie (Polygon/MultiPolygon, 6 desetinných míst).</summary>
    public string GeoJson { get; set; } = "";
}

public static class CatalogSchema
{
    public static void Configure(ModelBuilder b)
    {
        b.Entity<HonitbaCatalogEntry>(e =>
        {
            e.ToTable("HonitbaCatalog");
            e.HasIndex(x => x.UhulCode).IsUnique();
            e.HasIndex(x => x.Region);
            e.HasIndex(x => x.District);
            e.HasIndex(x => x.AdminStatus);
        });
        b.Entity<HonitbaCatalogBoundary>(e =>
        {
            e.ToTable("HonitbaCatalogBoundary");
            e.HasKey(x => x.EntryId);
            e.HasOne<HonitbaCatalogEntry>().WithOne().HasForeignKey<HonitbaCatalogBoundary>(x => x.EntryId).OnDelete(DeleteBehavior.Cascade);
        });
    }

    /// <summary>Ruční DDL pro existující databázi (EnsureCreated nové tabulky nepřidá). Musí odpovídat modelu výše.</summary>
    public static readonly string[] Ddl =
    [
        """
        CREATE TABLE IF NOT EXISTS "HonitbaCatalog" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_HonitbaCatalog" PRIMARY KEY,
            "UhulCode" TEXT NOT NULL, "Name" TEXT NOT NULL, "AreaHa" REAL NOT NULL,
            "OwnerType" TEXT NULL, "UserType" TEXT NULL, "HolderRaw" TEXT NULL, "UserRaw" TEXT NULL,
            "UserIco" TEXT NULL, "UserFirstName" TEXT NULL, "UserLastName" TEXT NULL,
            "Latitude" REAL NOT NULL, "Longitude" REAL NOT NULL,
            "MinLon" REAL NOT NULL, "MinLat" REAL NOT NULL, "MaxLon" REAL NOT NULL, "MaxLat" REAL NOT NULL,
            "SuggestedZoom" INTEGER NOT NULL,
            "RegionCode" INTEGER NULL, "Region" TEXT NULL, "DistrictCode" INTEGER NULL, "District" TEXT NULL,
            "OrpCode" INTEGER NULL, "Orp" TEXT NULL, "MunicipalityCode" INTEGER NULL, "Municipality" TEXT NULL,
            "AdminStatus" INTEGER NOT NULL, "AdminSource" TEXT NULL, "AdminResolvedAt" TEXT NULL,
            "Source" TEXT NOT NULL, "SourceDate" TEXT NOT NULL, "SourceVersion" TEXT NULL)
        """,
        """CREATE UNIQUE INDEX IF NOT EXISTS "IX_HonitbaCatalog_UhulCode" ON "HonitbaCatalog" ("UhulCode")""",
        """CREATE INDEX IF NOT EXISTS "IX_HonitbaCatalog_Region" ON "HonitbaCatalog" ("Region")""",
        """CREATE INDEX IF NOT EXISTS "IX_HonitbaCatalog_District" ON "HonitbaCatalog" ("District")""",
        """CREATE INDEX IF NOT EXISTS "IX_HonitbaCatalog_AdminStatus" ON "HonitbaCatalog" ("AdminStatus")""",
        """
        CREATE TABLE IF NOT EXISTS "HonitbaCatalogBoundary" (
            "EntryId" TEXT NOT NULL CONSTRAINT "PK_HonitbaCatalogBoundary" PRIMARY KEY,
            "GeoJson" TEXT NOT NULL,
            CONSTRAINT "FK_HonitbaCatalogBoundary_HonitbaCatalog_EntryId" FOREIGN KEY ("EntryId") REFERENCES "HonitbaCatalog" ("Id") ON DELETE CASCADE)
        """,
    ];

    /// <summary>Doplní chybějící tabulky a sloupce do existující control.db. Před změnou schématu udělá zálohu souboru.</summary>
    public static async Task UpgradeAsync(ControlDbContext db, string databasePath)
    {
        var conn = db.Database.GetDbConnection();
        await conn.OpenAsync();
        try
        {
            async Task<bool> Scalar(string sql) { await using var c = conn.CreateCommand(); c.CommandText = sql; return Convert.ToInt32(await c.ExecuteScalarAsync()) > 0; }

            var missingTables = !await Scalar("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='HonitbaCatalog'")
                                || !await Scalar("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='HonitbaCatalogBoundary'");
            var missingColumns = new List<(string Table, string Column)>();
            foreach (var (table, column) in new[]
            {
                ("Customers", "ContactTitleBefore"), ("Customers", "ContactTitleAfter"),
                ("Instances", "AdminTitleBefore"), ("Instances", "AdminTitleAfter"),
                ("Instances", "HospodarTitleBefore"), ("Instances", "HospodarTitleAfter"),
                ("InstanceHonitby", "CatalogEntryId"),
                ("Orders", "PriceCzk"), ("Orders", "InvoiceNumber"), ("Orders", "PaidOn"),
            })
                if (!await Scalar($"SELECT COUNT(*) FROM pragma_table_info('{table}') WHERE name = '{column}'")) missingColumns.Add((table, column));

            if ((missingTables || missingColumns.Count > 0) && File.Exists(databasePath))
            {
                await using (var c = conn.CreateCommand()) { c.CommandText = "PRAGMA wal_checkpoint(TRUNCATE)"; await c.ExecuteScalarAsync(); }
                File.Copy(databasePath, $"{databasePath}.bak-{DateTime.Now:yyyyMMdd-HHmmss}", overwrite: false);
            }

            foreach (var (table, column) in missingColumns)
                await db.Database.ExecuteSqlRawAsync($"ALTER TABLE \"{table}\" ADD COLUMN \"{column}\" TEXT NULL");
            foreach (var sql in Ddl) await db.Database.ExecuteSqlRawAsync(sql);
        }
        finally { await conn.CloseAsync(); }
    }
}
