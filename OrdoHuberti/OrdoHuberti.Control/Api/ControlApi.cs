using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using OrdoHuberti.Control.Contracts;
using OrdoHuberti.Control.Data;
using OrdoHuberti.Control.Services;

namespace OrdoHuberti.Control.Api;

/// <summary>Klíč k API pro klientské aplikace (WPF). Pořadí: konfigurace Control:ApiKey, jinak soubor api-key.txt v datové složce (vytvoří se při prvním spuštění).</summary>
public sealed class ApiKey(string value)
{
    public const string Scheme = "ControlApi";
    public const string Policy = "ControlApi";

    public string Value { get; } = value;

    public static ApiKey Resolve(IConfiguration config, string dataDirectory)
    {
        if (config["Control:ApiKey"] is { Length: >= 16 } configured) return new ApiKey(configured);
        var file = Path.Combine(dataDirectory, "api-key.txt");
        if (File.Exists(file) && File.ReadAllText(file).Trim() is { Length: >= 16 } stored) return new ApiKey(stored);
        var created = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        File.WriteAllText(file, created);
        Console.WriteLine($"Vytvořen klíč k API Controlu: {file}");
        return new ApiKey(created);
    }

    public bool Matches(string given) =>
        CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(given)), SHA256.HashData(Encoding.UTF8.GetBytes(Value)));
}

public sealed class ApiKeyHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder, ApiKey key)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var header = Request.Headers.Authorization.ToString();
        if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) return AuthenticateResult.NoResult();
        if (!key.Matches(header["Bearer ".Length..].Trim()))
        {
            await Task.Delay(500);
            return AuthenticateResult.Fail("Neplatný klíč.");
        }
        var identity = new System.Security.Claims.ClaimsIdentity([new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.Name, "api-klient")], ApiKey.Scheme);
        return AuthenticateResult.Success(new AuthenticationTicket(new System.Security.Claims.ClaimsPrincipal(identity), ApiKey.Scheme));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    }
}

public static class ControlApi
{
    private const string Actor = "api-klient";

    public static void MapControlApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1").RequireAuthorization(ApiKey.Policy).DisableAntiforgery();
        api.AddEndpointFilter(async (ctx, next) =>
        {
            try { return await next(ctx); }
            catch (InvalidOperationException ex) { return Results.BadRequest(new ApiErrorDto(ex.Message)); }
            catch (FileNotFoundException ex) { return Results.BadRequest(new ApiErrorDto(ex.Message)); }
            catch (Exception ex)
            {
                ctx.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("ControlApi").LogError(ex, "Chyba API {Path}", ctx.HttpContext.Request.Path);
                return Results.Json(new ApiErrorDto("Operace selhala: " + ex.GetType().Name + ". Podrobnosti jsou v logu Controlu."), statusCode: 500);
            }
        });

        api.MapGet("/status", () => Results.Ok(new ApiResultDto("OrdoHuberti Control API")));

        api.MapGet("/instances", async (IDbContextFactory<ControlDbContext> factory) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            var list = await db.Instances.AsNoTracking().Include(i => i.Customer).Include(i => i.Order).Include(i => i.Honitby).ToListAsync();
            return Results.Ok(list.OrderBy(i => i.Order?.ValidTo ?? DateOnly.MaxValue).ThenBy(i => i.Customer?.Name).Select(Summary).ToList());
        });

        api.MapGet("/instances/{id:guid}", async (Guid id, IDbContextFactory<ControlDbContext> factory) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            var i = await db.Instances.AsNoTracking().Include(x => x.Customer).Include(x => x.Order).Include(x => x.Honitby).FirstOrDefaultAsync(x => x.Id == id);
            if (i is null) return Results.NotFound(new ApiErrorDto("Instance neexistuje."));
            var c = i.Customer;
            return Results.Ok(new InstanceDetailDto(
                Summary(i), i.Order?.ValidFrom ?? DateOnly.FromDateTime(DateTime.Today), i.Order?.InvoiceNumber, i.Order?.Note, i.DatabasePath,
                i.Honitby.Select(h => new HonitbaDto(h.Id, h.Name, h.UhulCode, h.AreaHa, h.TenantId is not null)).ToList(),
                PersonName.Format(i.HospodarTitleBefore, i.HospodarName, i.HospodarTitleAfter), i.HospodarEmail,
                string.IsNullOrWhiteSpace(i.AdminName) ? null : PersonName.Format(i.AdminTitleBefore, i.AdminName, i.AdminTitleAfter), i.AdminEmail,
                c is null ? null : PersonName.Format(c.ContactTitleBefore, c.ContactName, c.ContactTitleAfter), c?.ContactEmail));
        });

        api.MapPost("/instances/{id:guid}/provision", async (Guid id, ProvisioningService provisioning) =>
        {
            await provisioning.ProvisionAsync(id, Actor);
            return Results.Ok(new ApiResultDto("Instance je založena.", id));
        });

        api.MapPut("/instances/{id:guid}/license", async (Guid id, LicenseUpdateDto dto, BusinessService business) =>
        {
            await business.UpdateLicenseAsync(id, dto, Actor);
            return Results.Ok(new ApiResultDto("Licence uložena.", id));
        });

        api.MapPost("/instances/{id:guid}/license/extend", async (Guid id, BusinessService business) =>
        {
            var to = await business.ExtendLicenseAsync(id, Actor);
            return Results.Ok(new ApiResultDto("Licence prodloužena do " + to.ToString("d. M. yyyy"), id));
        });

        api.MapPost("/instances/{id:guid}/status", async (Guid id, StatusChangeDto dto, BusinessService business) =>
        {
            var status = BusinessService.ParseStatus(dto.Status);
            if (status == InstanceStatus.Draft) throw new InvalidOperationException("Stav „Připravena k založení“ nelze nastavit ručně.");
            await business.ChangeStatusAsync(id, status, Actor);
            return Results.Ok(new ApiResultDto("Stav změněn.", id));
        });

        api.MapGet("/catalog", async (string? q, IDbContextFactory<ControlDbContext> factory) =>
        {
            var text = (q ?? "").Trim().Replace("%", "").Replace("_", "");
            if (text.Length < 2) return Results.Ok(Array.Empty<CatalogItemDto>());
            var like = "%" + text + "%";
            await using var db = await factory.CreateDbContextAsync();
            var found = await db.Catalog.AsNoTracking().Where(e => EF.Functions.Like(e.Name, like) || EF.Functions.Like(e.UhulCode, like)).OrderBy(e => e.UhulCode).Take(30).ToListAsync();
            var ids = found.Select(e => e.Id).ToList();
            var used = await db.InstanceHonitby.AsNoTracking().Where(h => h.CatalogEntryId != null && ids.Contains(h.CatalogEntryId.Value))
                .Select(h => new { Catalog = h.CatalogEntryId!.Value, h.InstanceId }).ToListAsync();
            return Results.Ok(found.Select(e => new CatalogItemDto(e.Id, e.UhulCode, e.Name, e.AreaHa, e.Region, e.District, e.Municipality,
                used.Where(u => u.Catalog == e.Id).Select(u => (Guid?)u.InstanceId).FirstOrDefault())).ToList());
        });

        // Stav honitby: Active = v založené instanci, Pending = objednána, instance ještě není založená (probíhá aktivace), Inactive = v žádné instanci.
        api.MapGet("/honitby", async (string? filter, string? q, IDbContextFactory<ControlDbContext> factory) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            var used = await (from h in db.InstanceHonitby.AsNoTracking()
                              join i in db.Instances.AsNoTracking() on h.InstanceId equals i.Id
                              select new { h.CatalogEntryId, h.UhulCode, h.InstanceId, Customer = i.Customer!.Name, Provisioned = i.DatabasePath != null }).ToListAsync();
            static string Norm(string? c) => (c ?? "").Trim().ToUpperInvariant().Replace("CZ", "");
            var byCatalog = used.Where(u => u.CatalogEntryId != null).GroupBy(u => u.CatalogEntryId!.Value).ToDictionary(g => g.Key, g => g.OrderByDescending(u => u.Provisioned).First());
            var byCode = used.Where(u => !string.IsNullOrWhiteSpace(u.UhulCode)).GroupBy(u => Norm(u.UhulCode)).ToDictionary(g => g.Key, g => g.OrderByDescending(u => u.Provisioned).First());

            var text = (q ?? "").Trim().Replace("%", "").Replace("_", "");
            var query = db.Catalog.AsNoTracking().AsQueryable();
            if (text.Length > 0)
            {
                var like = "%" + text + "%";
                query = query.Where(e => EF.Functions.Like(e.Name, like) || EF.Functions.Like(e.UhulCode, like) || EF.Functions.Like(e.Municipality!, like) || EF.Functions.Like(e.District!, like));
            }
            var all = await query.OrderBy(e => e.Name).Select(e => new { e.Id, e.UhulCode, e.Name, e.AreaHa, e.Region, e.District, e.Municipality }).ToListAsync();
            var rows = all.Select(e =>
            {
                var hit = byCatalog.GetValueOrDefault(e.Id) ?? byCode.GetValueOrDefault(Norm(e.UhulCode));
                var state = hit is null ? "Inactive" : hit.Provisioned ? "Active" : "Pending";
                var stateText = state switch { "Active" => "Aktivní", "Pending" => "Probíhá aktivace", _ => "Neaktivní" };
                return new CatalogRowDto(e.Id, e.UhulCode, e.Name, e.AreaHa, e.Region, e.District, e.Municipality, state, stateText, hit?.InstanceId, hit?.Customer);
            }).ToList();
            var shown = (filter ?? "all").ToLowerInvariant() switch
            {
                "active" => rows.Where(r => r.State == "Active").ToList(),
                "pending" => rows.Where(r => r.State == "Pending").ToList(),
                "inactive" => rows.Where(r => r.State == "Inactive").ToList(),
                _ => rows,
            };
            return Results.Ok(new CatalogListDto(rows.Count, rows.Count(r => r.State == "Active"), rows.Count(r => r.State == "Pending"), rows.Count(r => r.State == "Inactive"), shown));
        });

        api.MapPost("/orders", async (NewOrderDto dto, BusinessService business) =>
        {
            var id = await business.CreateOrderAsync(dto, Actor);
            return Results.Ok(new ApiResultDto("Objednávka zadána.", id));
        });

        api.MapPost("/honitba/copy", async (CopyHonitbaDto dto, BusinessService business, ProvisioningService provisioning) =>
        {
            if (dto.IncludeData && !dto.ConfirmData) throw new InvalidOperationException("Kopii dat je nutné výslovně potvrdit.");
            var target = dto.TargetInstanceId;
            if (target is null)
                target = await business.CreateInstanceAsync(dto.NewCustomer ?? throw new InvalidOperationException("Zadejte nového zákazníka."), Actor);
            var result = await provisioning.CopyHonitbaAsync(new CopyHonitbaRequest(dto.SourceInstanceId, dto.SourceHonitbaId, target.Value, dto.NewName, dto.IncludeData, dto.AllowOverwrite), Actor);
            return Results.Ok(new ApiResultDto("Zkopírováno: " + result, target));
        });

        api.MapGet("/backup", (BackupService backup) => Results.Ok(new BackupStateDto(backup.BackupDirectory, backup.IncludeInstances,
            backup.List().Select(b => new BackupDto(b.Name, b.At, b.Size)).ToList())));

        api.MapPost("/backup", async (BackupService backup) =>
        {
            var b = await backup.RunAsync();
            return Results.Ok(new ApiResultDto($"Záloha vytvořena: {b.Name} ({b.Size / 1048576.0:N1} MB) v {backup.BackupDirectory}"));
        });

        api.MapGet("/demos", async (DemoAdminService demos) => Results.Ok(await demos.ListAsync()));

        api.MapPost("/demos/{id:guid}/extend", async (Guid id, int? days, DemoAdminService demos) =>
        {
            var to = await demos.ExtendAsync(id, Math.Clamp(days ?? 30, 1, 365));
            return Results.Ok(new ApiResultDto("Demo prodlouženo do " + (to?.ToLocalTime().ToString("d. M. yyyy") ?? "?")));
        });

        api.MapDelete("/demos/{id:guid}", async (Guid id, DemoAdminService demos) =>
        {
            await demos.DeleteAsync(id);
            return Results.Ok(new ApiResultDto("Demo smazáno."));
        });

        api.MapPost("/demos/{id:guid}/convert", async (Guid id, DemoConversionService conversion) =>
        {
            var instanceId = await conversion.ConvertAsync(id, Actor);
            return Results.Ok(new ApiResultDto("Demo převedeno na instanci (zkušební). Demo ponecháno, smažte ho ručně.", instanceId));
        });

        api.MapGet("/audit", async (int? take, IDbContextFactory<ControlDbContext> factory) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            var rows = await db.Audit.AsNoTracking().OrderByDescending(a => a.Id).Take(Math.Clamp(take ?? 200, 1, 1000)).ToListAsync();
            return Results.Ok(rows.Select(a => new AuditDto(a.At, a.Actor, a.Action, a.Detail)).ToList());
        });
    }

    private static InstanceSummaryDto Summary(Instance i)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var existing = i.Order?.Number.StartsWith("EXISTUJICI-") == true;
        var (text, css) = existing ? ("Zaregistrovaná", "active") : LicenseInfo.Evaluate(i, i.Order, today);
        return new InstanceSummaryDto(
            i.Id, i.Customer?.Name ?? "", i.Slug, i.Status.ToString(), BusinessService.StatusText(i.Status), text, css,
            i.Order?.Number ?? "", i.Order?.ValidTo, LicenseInfo.DaysLeft(i.Order, today), i.Order?.PriceCzk, i.Order?.PaidOn,
            i.Honitby.Select(h => h.Name).ToList(), i.DatabasePath is not null, existing);
    }
}
