using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.EntityFrameworkCore;
using OrdoHuberti.Data;
using OrdoHuberti.Shared.Models;
using OrdoHuberti.Shared.Services;

namespace OrdoHuberti.Web.Services;

/// <summary>Seznam honiteb v databázi; drží se krátce v paměti, protože se mění zřídka.</summary>
public sealed class TenantDirectory : IHonitbaDirectory
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(1);
    private readonly IDbContextFactory<AppDbContext> _factory;
    private IReadOnlyList<Tenant>? _cache;
    private DateTime _loaded;

    public TenantDirectory(IDbContextFactory<AppDbContext> factory) => _factory = factory;

    public IReadOnlyList<Tenant> All()
    {
        if (_cache is { } cached && DateTime.UtcNow - _loaded < Lifetime) return cached;
        using var db = _factory.CreateDbContext();
        var list = db.Tenants.AsNoTracking().OrderBy(t => t.Name).ToList();
        _loaded = DateTime.UtcNow;
        return _cache = list;
    }

    public Tenant? Find(Guid id) => All().FirstOrDefault(t => t.Id == id);

    public IReadOnlyList<Tenant> Selectable(string? email, Guid? homeTenantId, Guid currentTenantId)
    {
        var list = All().Where(t => t.IsEnabled || t.Id == currentTenantId || t.Id == homeTenantId).ToList();
        var restricted = list.Where(t => t.MembersOnly && t.Id != currentTenantId && t.Id != homeTenantId).Select(t => t.Id).ToList();
        if (restricted.Count == 0) return list;
        var allowed = MemberOf(restricted, email);
        return list.Where(t => !restricted.Contains(t.Id) || allowed.Contains(t.Id)).ToList();
    }

    /// <summary>Honitby ze seznamu, ve kterých existuje člen s tímto e-mailem.</summary>
    public HashSet<Guid> MemberOf(IReadOnlyCollection<Guid> tenantIds, string? email)
    {
        if (string.IsNullOrWhiteSpace(email) || tenantIds.Count == 0) return new();
        using var db = _factory.CreateDbContext();
        return db.Members.AsNoTracking().Where(m => tenantIds.Contains(m.TenantId) && m.Email == email).Select(m => m.TenantId).ToHashSet();
    }

    public void Invalidate() => _cache = null;
}

/// <summary>
/// Aktivní honitba podle přihlášeného uživatele (claim TenantId, který u oprávněných určuje zvolená honitba).
/// Bez přihlášení platí výchozí honitba.
/// </summary>
public sealed class PrincipalTenantContext : ITenantContext
{
    private readonly DbTenantContext _fallback;
    private readonly TenantDirectory _directory;
    private readonly IHttpContextAccessor _http;
    private readonly AuthenticationStateProvider _auth;

    public PrincipalTenantContext(DbTenantContext fallback, TenantDirectory directory, IHttpContextAccessor http, AuthenticationStateProvider auth)
    {
        _fallback = fallback;
        _directory = directory;
        _http = http;
        _auth = auth;
    }

    public Tenant Current =>
        User()?.GetTenantId() is { } id && id != Guid.Empty && _directory.Find(id) is { } tenant ? tenant : _fallback.Current;

    private ClaimsPrincipal? User()
    {
        try
        {
            // V okruhu Blazoru je stav přihlášení už načtený, takže se nečeká.
            var state = _auth.GetAuthenticationStateAsync();
            if (state.IsCompletedSuccessfully && state.Result.User.Identity?.IsAuthenticated == true) return state.Result.User;
        }
        catch (InvalidOperationException)
        {
            // Požadavek mimo Blazor (API, export): použije se HttpContext.
        }

        var user = _http.HttpContext?.User;
        return user?.Identity?.IsAuthenticated == true ? user : null;
    }
}

public static class HonitbaSwitch
{
    public const string CookieName = "oh_honitba";

    /// <summary>Přepnutí honitby (formulář s antiforgery tokenem). Smí jen hospodář, předseda a administrátor.</summary>
    public static void MapHonitbaSwitch(this IEndpointRouteBuilder app)
    {
        app.MapPost("/honitba/prepnout", async (HttpContext ctx, IAntiforgery antiforgery, IDbContextFactory<AppDbContext> factory, TenantDirectory directory) =>
        {
            try
            {
                await antiforgery.ValidateRequestAsync(ctx);
            }
            catch (AntiforgeryValidationException)
            {
                return Results.BadRequest();
            }

            var user = ctx.User;
            if (user.Identity?.IsAuthenticated != true || !user.CanSwitchHonitba()) return Results.Forbid();

            var form = await ctx.Request.ReadFormAsync();
            if (!Guid.TryParse(form["id"], out var id) || directory.Find(id) is not { } target) return Results.BadRequest();

            if (user.GetHomeTenantId() == id)
            {
                ctx.Response.Cookies.Delete(CookieName);
                return Results.LocalRedirect("~/");
            }

            if (!target.IsEnabled) return Results.Forbid();
            if (user.GetHomeMemberId() is not { } homeMemberId) return Results.Forbid();
            await using var db = await factory.CreateDbContextAsync();
            var home = await db.Members.AsNoTracking().FirstOrDefaultAsync(m => m.Id == homeMemberId);
            var email = home?.Email ?? user.FindFirst(ClaimTypes.Email)?.Value;
            if (home is null || string.IsNullOrWhiteSpace(email)) return Results.Forbid();

            var isMember = await db.Members.AnyAsync(m => m.TenantId == id && m.Email == email);
            if (target.MembersOnly && !isMember) return Results.Forbid();

            // V cizí honitbě má uživatel vlastního člena (stejný e-mail a role), aby se k němu mohly vázat záznamy.
            if (!isMember)
            {
                db.Members.Add(new Member { TenantId = id, FullName = home.FullName, Email = email, Role = home.Role });
                await db.SaveChangesAsync();
            }

            ctx.Response.Cookies.Append(CookieName, id.ToString(), new CookieOptions
            {
                HttpOnly = true,
                Secure = ctx.Request.IsHttps,
                SameSite = SameSiteMode.Lax,
                Expires = DateTimeOffset.UtcNow.AddYears(1),
                IsEssential = true,
            });
            return Results.LocalRedirect("~/");
        });
    }
}
