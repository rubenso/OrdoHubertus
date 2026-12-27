using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using OrdoHuberti.Data;
using OrdoHuberti.Shared.Models;
using OrdoHuberti.Shared.Services;

namespace OrdoHuberti.Web.Services;

/// <summary>Cesty k datovým souborům serveru.</summary>
public sealed record ServerPaths(string DataDirectory)
{
    public string AppDatabase => Path.Combine(DataDirectory, "ordohuberti.db");
    public string IdentityDatabase => Path.Combine(DataDirectory, "identity.db");
    public string BackupDirectory => Path.Combine(DataDirectory, "backups");
}

/// <summary>Přihlašovací účet. Oprávnění (role) se neukládají sem, ale u člena v hlavní databázi.</summary>
public class AppUser : IdentityUser
{
    public Guid? MemberId { get; set; }
    public Guid TenantId { get; set; }
}

public class AuthDbContext : IdentityDbContext<AppUser>
{
    public AuthDbContext(DbContextOptions<AuthDbContext> options) : base(options) { }

    public DbSet<DemoSignup> DemoSignups => Set<DemoSignup>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.Entity<DemoSignup>().HasIndex(s => s.Email);
    }
}

public sealed class AuthDesignTimeFactory : Microsoft.EntityFrameworkCore.Design.IDesignTimeDbContextFactory<AuthDbContext>
{
    public AuthDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<AuthDbContext>().UseSqlite("Data Source=design-identity.db").Options);
}

/// <summary>Do přihlášení (cookie i token) přidá identifikaci člena a spolku.</summary>
public sealed class AppClaimsFactory : UserClaimsPrincipalFactory<AppUser>
{
    public AppClaimsFactory(UserManager<AppUser> userManager, IOptions<IdentityOptions> options) : base(userManager, options) { }

    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(AppUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        identity.AddClaim(new Claim(OrdoClaims.TenantId, user.TenantId.ToString()));
        if (user.MemberId is { } m) identity.AddClaim(new Claim(OrdoClaims.MemberId, m.ToString()));
        return identity;
    }
}

/// <summary>
/// Při každém požadavku doplní roli a jméno podle člena v databázi, takže změna role
/// (nebo smazání člena) platí hned pro nové požadavky a nové tokeny.
/// Hospodář, předseda a administrátor mají v cookie zvolenou honitbu; pak se TenantId a MemberId nahradí
/// údaji z té honitby (domovská honitba zůstává v claimech Home*). Mobilní token se nemění.
/// </summary>
public sealed class MemberClaimsTransformation : IClaimsTransformation
{
    private static readonly HashSet<string> Rebuilt = new()
    {
        ClaimTypes.Role, ClaimTypes.Name, OrdoClaims.TenantId, OrdoClaims.MemberId,
        OrdoClaims.HomeTenantId, OrdoClaims.HomeMemberId, OrdoClaims.CanSwitchHonitba, OrdoClaims.IsAdmin,
        OrdoClaims.CanViewAs, OrdoClaims.ViewAs,
    };

    private readonly IDbContextFactory<AppDbContext> _factory;
    private readonly IHttpContextAccessor _http;
    private readonly TenantDirectory _directory;

    public MemberClaimsTransformation(IDbContextFactory<AppDbContext> factory, IHttpContextAccessor http, TenantDirectory directory)
    {
        _factory = factory;
        _http = http;
        _directory = directory;
    }

    public async Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
    {
        if (principal.Identity is not { IsAuthenticated: true } src) return principal;

        var identity = new ClaimsIdentity(src.AuthenticationType, ClaimTypes.Name, ClaimTypes.Role);
        foreach (var c in principal.Claims.Where(c => !Rebuilt.Contains(c.Type)))
            identity.AddClaim(c);

        var homeTenantId = principal.GetHomeTenantId();
        var homeMemberId = principal.GetHomeMemberId();
        var tenantId = homeTenantId;
        var memberId = homeMemberId;
        var name = principal.FindFirst(ClaimTypes.Email)?.Value ?? principal.Identity.Name;
        var canSwitch = false;

        if (homeMemberId is { } home)
        {
            await using var db = await _factory.CreateDbContextAsync();
            var member = await db.Members.AsNoTracking().FirstOrDefaultAsync(m => m.Id == home);
            if (member is not null)
            {
                canSwitch = Policies.IsManage(member.Role);

                // Zvolená honitba z cookie platí jen pro web (ne pro mobilní token) a jen pro oprávněné.
                if (canSwitch && src.AuthenticationType == IdentityConstants.ApplicationScheme
                    && Guid.TryParse(_http.HttpContext?.Request.Cookies[HonitbaSwitch.CookieName], out var chosen) && chosen != homeTenantId
                    && _directory.Find(chosen) is { IsEnabled: true })
                {
                    var email = member.Email ?? principal.FindFirst(ClaimTypes.Email)?.Value;
                    var other = email is null ? null
                        : await db.Members.AsNoTracking().FirstOrDefaultAsync(m => m.TenantId == chosen && m.Email == email);
                    if (other is not null)
                    {
                        tenantId = chosen;
                        memberId = other.Id;
                        member = other;
                    }
                }

                var role = member.Role;
                var isAdmin = member.IsAdmin;

                // Skutečný administrátor na webu smí vidět aplikaci jako jiná role; ověřuje se při každém požadavku.
                if (src.AuthenticationType == IdentityConstants.ApplicationScheme && Policies.IsAdministrator(member.Role, member.IsAdmin))
                {
                    identity.AddClaim(new Claim(OrdoClaims.CanViewAs, "1"));
                    if (Enum.TryParse<MemberRole>(_http.HttpContext?.Request.Cookies[ViewAsSwitch.CookieName], out var viewAs)
                        && Enum.IsDefined(viewAs) && viewAs != member.Role)
                    {
                        identity.AddClaim(new Claim(OrdoClaims.ViewAs, member.Role.ToString()));
                        role = viewAs;
                        isAdmin = false;
                        canSwitch = Policies.IsManage(role);
                    }
                }

                identity.AddClaim(new Claim(ClaimTypes.Role, role.ToString()));
                if (isAdmin) identity.AddClaim(new Claim(OrdoClaims.IsAdmin, "1"));
                if (!string.IsNullOrWhiteSpace(member.FullName)) name = member.FullName;
            }
        }

        if (tenantId is { } t) identity.AddClaim(new Claim(OrdoClaims.TenantId, t.ToString()));
        if (memberId is { } m) identity.AddClaim(new Claim(OrdoClaims.MemberId, m.ToString()));
        if (homeTenantId is { } ht) identity.AddClaim(new Claim(OrdoClaims.HomeTenantId, ht.ToString()));
        if (homeMemberId is { } hm) identity.AddClaim(new Claim(OrdoClaims.HomeMemberId, hm.ToString()));
        if (canSwitch) identity.AddClaim(new Claim(OrdoClaims.CanSwitchHonitba, "1"));

        identity.AddClaim(new Claim(ClaimTypes.Name, name ?? ""));
        return new ClaimsPrincipal(identity);
    }
}

public sealed class WebAuthService : IAuthService
{
    public bool SupportsInlineLogin => false;
    public string? ServerUrl => null;
    public Task<string?> LoginAsync(string serverUrl, string email, string password) => Task.FromResult<string?>("Přihlášení probíhá na stránce /login.");
    public Task LogoutAsync() => Task.CompletedTask;
}
