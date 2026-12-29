using Microsoft.EntityFrameworkCore;

namespace OrdoHuberti.Control.Data;

public enum InstanceStatus { Draft = 0, Trial = 1, Active = 2, Suspended = 3 }

public static class PersonName
{
    /// <summary>Složí jméno s tituly: titul před jménem, titul za jménem za čárkou (Ing. Jan Novák, Ph.D.).</summary>
    public static string Format(string? titleBefore, string? name, string? titleAfter)
    {
        var core = string.Join(' ', new[] { titleBefore?.Trim(), name?.Trim() }.Where(s => !string.IsNullOrEmpty(s)));
        return string.IsNullOrWhiteSpace(titleAfter) ? core : core.Length == 0 ? titleAfter.Trim() : core + ", " + titleAfter.Trim();
    }
}

/// <summary>Obchodní údaje zákazníka (provozovatel hunting organizace).</summary>
public class Customer
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string? Ico { get; set; }
    public string? Address { get; set; }
    public string? ContactTitleBefore { get; set; }
    public string? ContactName { get; set; }
    public string? ContactTitleAfter { get; set; }
    public string? ContactEmail { get; set; }
    public string? ContactPhone { get; set; }
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Objednávka s licencí. Jedna objednávka vede k jedné instanci (model nebrání více honitbám v instanci).</summary>
public class Order
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public string Number { get; set; } = "";
    public DateOnly ValidFrom { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public DateOnly? ValidTo { get; set; }
    public string? Note { get; set; }
    /// <summary>Cena licence v Kč za období platnosti (bez DPH, pokud není v poznámce uvedeno jinak).</summary>
    public decimal? PriceCzk { get; set; }
    public string? InvoiceNumber { get; set; }
    public DateOnly? PaidOn { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Zákaznická instance: vlastní databáze OrdoHuberti. Správce instance nemusí být členem honitby.</summary>
public class Instance
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrderId { get; set; }
    public Order? Order { get; set; }
    public Guid CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public string Slug { get; set; } = "";
    public InstanceStatus Status { get; set; } = InstanceStatus.Draft;
    public string? DatabasePath { get; set; }
    public string? SchemaVersion { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ProvisionedAt { get; set; }

    public string? AdminTitleBefore { get; set; }
    public string? AdminName { get; set; }
    public string? AdminTitleAfter { get; set; }
    public string? AdminEmail { get; set; }
    public string? HospodarTitleBefore { get; set; }
    public string? HospodarName { get; set; }
    public string? HospodarTitleAfter { get; set; }
    public string? HospodarEmail { get; set; }
    public string? HospodarPhone { get; set; }

    public List<InstanceHonitba> Honitby { get; set; } = new();
}

public class InstanceHonitba
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid InstanceId { get; set; }
    public string Name { get; set; } = "";
    public string? UhulCode { get; set; }
    public decimal AreaHa { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }

    /// <summary>Id honitby (spolku) v databázi instance; vyplní se po založení.</summary>
    public Guid? TenantId { get; set; }

    /// <summary>Záznam v katalogu honiteb, ze kterého honitba vznikla (null = zadáno ručně / dříve).</summary>
    public Guid? CatalogEntryId { get; set; }
}

/// <summary>Záznam o činnosti provozovatele (založení, vstup podpory, změna stavu).</summary>
public class AuditEntry
{
    public long Id { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;
    public string Actor { get; set; } = "";
    public string Action { get; set; } = "";
    public Guid? InstanceId { get; set; }
    public string? Detail { get; set; }
}

public class ControlDbContext(DbContextOptions<ControlDbContext> options) : DbContext(options)
{
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<Instance> Instances => Set<Instance>();
    public DbSet<InstanceHonitba> InstanceHonitby => Set<InstanceHonitba>();
    public DbSet<AuditEntry> Audit => Set<AuditEntry>();
    public DbSet<HonitbaCatalogEntry> Catalog => Set<HonitbaCatalogEntry>();
    public DbSet<HonitbaCatalogBoundary> CatalogBoundaries => Set<HonitbaCatalogBoundary>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Instance>().HasIndex(i => i.Slug).IsUnique();
        b.Entity<Instance>().HasOne(i => i.Order).WithMany().HasForeignKey(i => i.OrderId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Instance>().HasOne(i => i.Customer).WithMany().HasForeignKey(i => i.CustomerId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Instance>().HasMany(i => i.Honitby).WithOne().HasForeignKey(h => h.InstanceId).OnDelete(DeleteBehavior.Cascade);
        CatalogSchema.Configure(b);
        b.Entity<Order>().HasOne(o => o.Customer).WithMany().HasForeignKey(o => o.CustomerId).OnDelete(DeleteBehavior.Restrict);
    }
}
