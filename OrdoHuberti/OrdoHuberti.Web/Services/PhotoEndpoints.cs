using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using OrdoHuberti.Data;
using OrdoHuberti.Shared.Models;
using OrdoHuberti.Shared.Services;

namespace OrdoHuberti.Web.Services;

/// <summary>Fotografie úlovků: zobrazení na webu a nahrávání z mobilní aplikace.</summary>
public static class PhotoEndpoints
{
    private static readonly AuthorizeAttribute BearerOnly = new() { AuthenticationSchemes = IdentityConstants.BearerScheme };
    private static readonly string[] Types = ["image/jpeg", "image/png", "image/webp"];

    public static void MapHarvestPhotos(this IEndpointRouteBuilder app)
    {
        // Snímek smí vidět každý člen spolku, stejně jako lovecký deník.
        app.MapGet("/foto/{id:guid}", async (Guid id, HttpContext ctx, ITenantContext tenant, IDbContextFactory<AppDbContext> factory) =>
        {
            var user = ctx.User;
            if (user.GetTenantId() != tenant.Current.Id || user.GetRole() is null) return Results.Forbid();

            await using var db = await factory.CreateDbContextAsync();
            var photo = await db.HarvestPhotos.AsNoTracking()
                .Where(p => p.Id == id && p.TenantId == tenant.Current.Id)
                .Select(p => new { p.Data, p.ContentType }).FirstOrDefaultAsync();
            if (photo is null || !Types.Contains(photo.ContentType)) return Results.NotFound();

            ctx.Response.Headers["Cache-Control"] = "private, max-age=86400";
            ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
            return Results.File(photo.Data, photo.ContentType);
        }).RequireAuthorization(Policies.FullMember);

        app.MapPut("/api/photos/{id:guid}", async (Guid id, HarvestPhoto upload, HttpContext ctx, ITenantContext tenant, IDbContextFactory<AppDbContext> factory) =>
        {
            if (Caller(ctx, tenant) is not { } caller) return Results.Forbid();
            if (!Types.Contains(upload.ContentType) || upload.Data.Length == 0 || upload.Data.Length > HarvestPhoto.MaxBytes || !LooksLikeImage(upload.Data))
                return Results.BadRequest();

            await using var db = await factory.CreateDbContextAsync();
            var tid = tenant.Current.Id;
            if (await db.HarvestPhotos.IgnoreQueryFilters().AnyAsync(p => p.Id == id)) return Results.NoContent();

            var record = await db.Records.AsNoTracking().FirstOrDefaultAsync(r => r.Id == upload.HarvestRecordId && r.TenantId == tid);
            if (record is null) return Results.NotFound();
            if (!MayChange(caller, record)) return Results.Forbid();
            if (await db.HarvestPhotos.CountAsync(p => p.TenantId == tid && p.HarvestRecordId == record.Id) >= HarvestPhoto.MaxPerRecord)
                return Results.Conflict();

            db.HarvestPhotos.Add(new HarvestPhoto
            {
                Id = id, TenantId = tid, HarvestRecordId = record.Id, ContentType = upload.ContentType, Data = upload.Data,
                TakenAt = DateTime.SpecifyKind(upload.TakenAt, DateTimeKind.Utc),
                Latitude = upload.Latitude, Longitude = upload.Longitude,
            });
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).RequireAuthorization(BearerOnly);

        app.MapDelete("/api/photos/{id:guid}", async (Guid id, HttpContext ctx, ITenantContext tenant, IDbContextFactory<AppDbContext> factory) =>
        {
            if (Caller(ctx, tenant) is not { } caller) return Results.Forbid();

            await using var db = await factory.CreateDbContextAsync();
            var tid = tenant.Current.Id;
            var photo = await db.HarvestPhotos.FirstOrDefaultAsync(p => p.Id == id && p.TenantId == tid);
            if (photo is null) return Results.NoContent();

            var record = await db.Records.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(r => r.Id == photo.HarvestRecordId);
            if (record is null || !MayChange(caller, record)) return Results.Forbid();

            photo.IsDeleted = true;
            photo.Data = Array.Empty<byte>();
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).RequireAuthorization(BearerOnly);
    }

    private static (MemberRole Role, Guid MemberId)? Caller(HttpContext ctx, ITenantContext tenant)
    {
        var user = ctx.User;
        if (user.GetRole() is not { } role || user.GetMemberId() is not { } me || user.GetTenantId() != tenant.Current.Id) return null;
        return Policies.IsFullMember(role) ? (role, me) : null;
    }

    // Hospodář mění vše, ostatní členové jen fotografie svých úlovků.
    private static bool MayChange((MemberRole Role, Guid MemberId) caller, HarvestRecord record) =>
        Policies.IsManage(caller.Role) || record.MemberId == caller.MemberId;

    private static bool LooksLikeImage(byte[] d) =>
        d.Length > 12 && (
            (d[0] == 0xFF && d[1] == 0xD8 && d[2] == 0xFF) ||
            (d[0] == 0x89 && d[1] == 0x50 && d[2] == 0x4E && d[3] == 0x47) ||
            (d[0] == 'R' && d[1] == 'I' && d[2] == 'F' && d[3] == 'F' && d[8] == 'W' && d[9] == 'E' && d[10] == 'B' && d[11] == 'P'));
}
