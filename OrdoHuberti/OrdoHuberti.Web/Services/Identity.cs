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
/// </summary>
public sealed class MemberClaimsTransformation : IClaimsTransformation
{
    private readonly IDbContextFactory<AppDbContext> _factory;

    public MemberClaimsTransformation(IDbContextFactory<AppDbContext> factory) => _factory = factory;

    public async Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
    {
        if (principal.Identity is not { IsAuthenticated: true } src) return principal;

        var identity = new ClaimsIdentity(src.AuthenticationType, ClaimTypes.Name, ClaimTypes.Role);
        foreach (var c in principal.Claims.Where(c => c.Type != ClaimTypes.Role && c.Type != ClaimTypes.Name))
            identity.AddClaim(c);

        var name = principal.FindFirst(ClaimTypes.Email)?.Value ?? principal.Identity.Name;
        if (principal.GetMemberId() is { } memberId)
        {
            await using var db = await _factory.CreateDbContextAsync();
            var member = await db.Members.AsNoTracking().FirstOrDefaultAsync(m => m.Id == memberId);
            if (member is not null)
            {
                identity.AddClaim(new Claim(ClaimTypes.Role, member.Role.ToString()));
                if (!string.IsNullOrWhiteSpace(member.FullName)) name = member.FullName;
            }
        }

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
