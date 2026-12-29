using Microsoft.EntityFrameworkCore;
using OrdoHuberti.Control.Contracts;
using OrdoHuberti.Control.Data;

namespace OrdoHuberti.Control.Services;

/// <summary>Obchodní operace Controlu (objednávky, licence, stav instance). Sdílí je webové UI i API; všechny zapisují audit.</summary>
public sealed class BusinessService(IDbContextFactory<ControlDbContext> controlFactory)
{
    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    public static InstanceStatus ParseStatus(string status) =>
        Enum.TryParse<InstanceStatus>(status, true, out var s) && Enum.IsDefined(s) ? s : throw new InvalidOperationException("Neznámý stav instance.");

    private static async Task<string> UniqueSlugAsync(ControlDbContext db, string name)
    {
        var baseSlug = ProvisioningService.MakeSlug(name);
        var slug = baseSlug;
        for (var k = 2; await db.Instances.AnyAsync(i => i.Slug == slug); k++) slug = baseSlug + "-" + k;
        return slug;
    }

    /// <summary>Zadá objednávku: zákazník, licence a instance s honitbami z katalogu (databáze instance se zakládá zvlášť).</summary>
    public async Task<Guid> CreateOrderAsync(NewOrderDto dto, string actor)
    {
        if (string.IsNullOrWhiteSpace(dto.CustomerName)) throw new InvalidOperationException("Zadejte název organizace.");
        var honitby = dto.Honitby.Where(h => !string.IsNullOrWhiteSpace(h.Name)).ToList();
        if (honitby.Count == 0) throw new InvalidOperationException("Vyberte z katalogu alespoň jednu honitbu.");
        if (dto.ValidFrom is { } f && dto.ValidTo is { } t && t < f) throw new InvalidOperationException("Konec platnosti nesmí být před začátkem.");
        if (dto.PriceCzk is < 0) throw new InvalidOperationException("Cena nesmí být záporná.");

        await using var db = await controlFactory.CreateDbContextAsync();
        var entries = await db.Catalog.AsNoTracking().Where(e => honitby.Select(h => h.CatalogId).Contains(e.Id)).ToDictionaryAsync(e => e.Id);
        foreach (var h in honitby)
        {
            if (!entries.ContainsKey(h.CatalogId)) throw new InvalidOperationException("Honitba v katalogu neexistuje.");
            // Aktivace nesmí tiše vytvořit druhou instanci téže honitby.
            var used = await db.InstanceHonitby.AnyAsync(x => x.CatalogEntryId == h.CatalogId);
            if (used && !h.ConfirmDuplicate) throw new InvalidOperationException($"Honitba {entries[h.CatalogId].UhulCode} už je aktivována v jiné instanci. Potvrďte, že ji chcete aktivovat znovu.");
        }

        var customer = new Customer
        {
            Name = dto.CustomerName.Trim(), Ico = Clean(dto.Ico), Address = Clean(dto.Address),
            ContactTitleBefore = Clean(dto.ContactTitleBefore), ContactName = Clean(dto.ContactName), ContactTitleAfter = Clean(dto.ContactTitleAfter),
            ContactEmail = Clean(dto.ContactEmail), ContactPhone = Clean(dto.ContactPhone),
        };
        var order = new Order
        {
            CustomerId = customer.Id,
            Number = Clean(dto.OrderNumber) ?? DateTime.Today.ToString("yyyyMMdd") + "-" + (await db.Orders.CountAsync() + 1),
            ValidFrom = dto.ValidFrom ?? DateOnly.FromDateTime(DateTime.Today), ValidTo = dto.ValidTo, PriceCzk = dto.PriceCzk,
        };
        var instance = new Instance
        {
            OrderId = order.Id, CustomerId = customer.Id, Slug = await UniqueSlugAsync(db, customer.Name),
            AdminTitleBefore = Clean(dto.AdminTitleBefore), AdminName = Clean(dto.AdminName), AdminTitleAfter = Clean(dto.AdminTitleAfter), AdminEmail = Clean(dto.AdminEmail),
            HospodarTitleBefore = Clean(dto.HospodarTitleBefore), HospodarName = Clean(dto.HospodarName), HospodarTitleAfter = Clean(dto.HospodarTitleAfter),
            HospodarEmail = Clean(dto.HospodarEmail), HospodarPhone = Clean(dto.HospodarPhone),
        };
        foreach (var h in honitby)
        {
            var e = entries[h.CatalogId];
            instance.Honitby.Add(new InstanceHonitba { Name = h.Name.Trim(), UhulCode = e.UhulCode, AreaHa = (decimal)e.AreaHa, Latitude = e.Latitude, Longitude = e.Longitude, CatalogEntryId = e.Id });
        }

        db.Add(customer); db.Add(order); db.Add(instance);
        db.Audit.Add(new AuditEntry { Actor = actor, Action = "Zadána objednávka", InstanceId = instance.Id, Detail = customer.Name });
        await db.SaveChangesAsync();
        return instance.Id;
    }

    /// <summary>Nový zákazník, objednávka a prázdná instance (honitba se do ní zkopíruje následně).</summary>
    public async Task<Guid> CreateInstanceAsync(NewCustomerDto dto, string actor)
    {
        if (string.IsNullOrWhiteSpace(dto.Name)) throw new InvalidOperationException("Zadejte název organizace nového zákazníka.");
        if (dto.ValidFrom is { } f && dto.ValidTo is { } t && t < f) throw new InvalidOperationException("Konec platnosti nesmí být před začátkem.");
        await using var db = await controlFactory.CreateDbContextAsync();
        var customer = new Customer { Name = dto.Name.Trim(), Ico = Clean(dto.Ico) };
        var order = new Order
        {
            CustomerId = customer.Id, Number = DateTime.Today.ToString("yyyyMMdd") + "-" + (await db.Orders.CountAsync() + 1),
            ValidFrom = dto.ValidFrom ?? DateOnly.FromDateTime(DateTime.Today), ValidTo = dto.ValidTo,
        };
        var instance = new Instance
        {
            OrderId = order.Id, CustomerId = customer.Id, Slug = await UniqueSlugAsync(db, customer.Name),
            HospodarName = Clean(dto.HospodarName), HospodarEmail = Clean(dto.HospodarEmail),
        };
        db.Add(customer); db.Add(order); db.Add(instance);
        db.Audit.Add(new AuditEntry { Actor = actor, Action = "Zadána objednávka (kopie honitby)", InstanceId = instance.Id, Detail = customer.Name });
        await db.SaveChangesAsync();
        return instance.Id;
    }

    private static async Task<Order> LoadOrderAsync(ControlDbContext db, Guid instanceId)
    {
        var order = await db.Orders.FirstOrDefaultAsync(o => db.Instances.Any(i => i.Id == instanceId && i.OrderId == o.Id)) ?? throw new InvalidOperationException("Objednávka neexistuje.");
        if (order.Number.StartsWith("EXISTUJICI-")) throw new InvalidOperationException("Licenci zaregistrované existující instance nelze měnit.");
        return order;
    }

    public async Task UpdateLicenseAsync(Guid instanceId, LicenseUpdateDto dto, string actor)
    {
        if (dto.ValidTo is { } to && to < dto.ValidFrom) throw new InvalidOperationException("Konec platnosti nesmí být před začátkem.");
        if (dto.PriceCzk is < 0) throw new InvalidOperationException("Cena nesmí být záporná.");
        await using var db = await controlFactory.CreateDbContextAsync();
        var order = await LoadOrderAsync(db, instanceId);
        order.ValidFrom = dto.ValidFrom; order.ValidTo = dto.ValidTo; order.PriceCzk = dto.PriceCzk;
        order.InvoiceNumber = Clean(dto.InvoiceNumber); order.PaidOn = dto.PaidOn; order.Note = Clean(dto.Note);
        db.Audit.Add(new AuditEntry
        {
            Actor = actor, Action = "Upravena licence", InstanceId = instanceId,
            Detail = $"{dto.ValidFrom:d. M. yyyy} – {(dto.ValidTo is { } v ? v.ToString("d. M. yyyy") : "bez konce")}, cena {dto.PriceCzk?.ToString("N0") ?? "—"} Kč",
        });
        await db.SaveChangesAsync();
    }

    /// <summary>Prodloužení o 12 měsíců naváže na konec dosavadní platnosti; je-li prošlá nebo není zadána, počítá se od dneška.</summary>
    public async Task<DateOnly> ExtendLicenseAsync(Guid instanceId, string actor)
    {
        await using var db = await controlFactory.CreateDbContextAsync();
        var order = await LoadOrderAsync(db, instanceId);
        var today = DateOnly.FromDateTime(DateTime.Today);
        var to = (order.ValidTo is { } cur && cur >= today ? cur : today).AddMonths(12);
        order.ValidTo = to;
        db.Audit.Add(new AuditEntry { Actor = actor, Action = "Prodloužena licence", InstanceId = instanceId, Detail = "do " + to.ToString("d. M. yyyy") });
        await db.SaveChangesAsync();
        return to;
    }

    public async Task ChangeStatusAsync(Guid instanceId, InstanceStatus status, string actor)
    {
        await using var db = await controlFactory.CreateDbContextAsync();
        var inst = await db.Instances.FirstOrDefaultAsync(i => i.Id == instanceId) ?? throw new InvalidOperationException("Instance neexistuje.");
        var old = inst.Status;
        if (old == status) return;
        inst.Status = status;
        db.Audit.Add(new AuditEntry { Actor = actor, Action = "Změněn stav instance", InstanceId = instanceId, Detail = $"{StatusText(old)} → {StatusText(status)}" });
        await db.SaveChangesAsync();
    }

    public static string StatusText(InstanceStatus s) => s switch
    {
        InstanceStatus.Draft => "Připravena k založení",
        InstanceStatus.Trial => "Zkušební",
        InstanceStatus.Active => "Aktivní",
        _ => "Pozastavená",
    };
}
