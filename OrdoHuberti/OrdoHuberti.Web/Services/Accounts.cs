using System.Net.Mail;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using OrdoHuberti.Data;
using OrdoHuberti.Shared.Models;
using OrdoHuberti.Shared.Services;

namespace OrdoHuberti.Web.Services;

public static class AccountSeeder
{
    private const string DevPassword = "Heslo123!";

    /// <summary>Při prázdné databázi účtů založí administrátora; ve vývoji i ukázkové účty členů.</summary>
    public static async Task SeedAsync(IServiceProvider services, IConfiguration config, IHostEnvironment env)
    {
        await using var scope = services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var auth = sp.GetRequiredService<AuthDbContext>();
        await auth.Database.MigrateAsync();

        var tenant = sp.GetRequiredService<ITenantContext>().Current;
        var users = sp.GetRequiredService<UserManager<AppUser>>();
        var factory = sp.GetRequiredService<IDbContextFactory<AppDbContext>>();
        var log = sp.GetRequiredService<ILoggerFactory>().CreateLogger("AccountSeeder");

        if (tenant.Id == Guid.Empty) return;

        if (!await users.Users.AnyAsync())
        {
            var email = config["Seed:AdminEmail"] ?? (env.IsDevelopment() ? "admin@example.cz" : "admin@ordohuberti.local");
            var password = config["Seed:AdminPassword"];
            var generated = string.IsNullOrEmpty(password);
            if (generated) password = env.IsDevelopment() ? DevPassword : GeneratePassword();

            var memberId = await EnsureMemberAsync(factory, tenant.Id, email, "Administrátor", MemberRole.Admin);
            var result = await users.CreateAsync(
                new AppUser { UserName = email, Email = email, EmailConfirmed = true, MemberId = memberId, TenantId = tenant.Id }, password!);
            if (!result.Succeeded)
                throw new InvalidOperationException("Nepodařilo se založit administrátora: " + string.Join("; ", result.Errors.Select(e => e.Description)));

            log.LogWarning("Založen administrátorský účet {Email}.{Password} Heslo po prvním přihlášení změňte.",
                email, generated && !env.IsDevelopment() ? " Vygenerované heslo: " + password + "." : "");
        }

        if (config.GetValue("Seed:DemoAccounts", env.IsDevelopment()))
        {
            await using var db = await factory.CreateDbContextAsync();
            var members = await db.Members.Where(m => m.TenantId == tenant.Id && m.Email != null).ToListAsync();
            foreach (var m in members)
            {
                if (await users.Users.AnyAsync(u => u.MemberId == m.Id)) continue;
                if (await users.FindByEmailAsync(m.Email!) is not null) continue;
                await users.CreateAsync(
                    new AppUser { UserName = m.Email, Email = m.Email, EmailConfirmed = true, MemberId = m.Id, TenantId = tenant.Id }, DevPassword);
            }
        }
    }

    private static async Task<Guid> EnsureMemberAsync(IDbContextFactory<AppDbContext> factory, Guid tenantId, string email, string name, MemberRole role)
    {
        await using var db = await factory.CreateDbContextAsync();
        var existing = await db.Members.FirstOrDefaultAsync(m => m.TenantId == tenantId && m.Email == email);
        if (existing is not null) return existing.Id;
        var member = new Member { TenantId = tenantId, FullName = name, Email = email, Role = role };
        db.Members.Add(member);
        await db.SaveChangesAsync();
        return member.Id;
    }

    internal static string GeneratePassword()
    {
        const string letters = "abcdefghjkmnpqrstuvwxyz";
        const string all = letters + "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
        var chars = new char[16];
        for (var i = 0; i < chars.Length; i++) chars[i] = all[RandomNumberGenerator.GetInt32(all.Length)];
        chars[0] = letters[RandomNumberGenerator.GetInt32(letters.Length)];
        chars[1] = (char)('2' + RandomNumberGenerator.GetInt32(8));
        return new string(chars);
    }
}

/// <summary>Správa účtů členů z webové administrace. Volající musí být hospodář (správce) – kontroluje se zde, ne jen v UI.</summary>
public sealed class AccountAdmin : IAccountAdmin
{
    private readonly IServiceScopeFactory _scopes;
    private readonly AuthenticationStateProvider _auth;
    private readonly ITenantContext _tenant;
    private readonly IDbContextFactory<AppDbContext> _factory;
    private readonly PasswordLinks _links;

    public AccountAdmin(IServiceScopeFactory scopes, AuthenticationStateProvider auth, ITenantContext tenant, IDbContextFactory<AppDbContext> factory, PasswordLinks links)
    {
        _scopes = scopes;
        _auth = auth;
        _tenant = tenant;
        _factory = factory;
        _links = links;
    }

    public async Task<string?> SendPasswordLinkAsync(Guid memberId, string email, string appUrl)
    {
        var role = await CallerRoleAsync();
        if (role is null || !Policies.IsManage(role.Value)) return "Nemáte oprávnění spravovat účty.";
        if (!_links.IsConfigured) return "Odesílání e-mailů není na serveru nastavené.";

        email = email.Trim();
        var current = await FindAccountEmailAsync(memberId);
        var isNew = current is null;
        if (current is null || !string.Equals(current, email, StringComparison.OrdinalIgnoreCase))
        {
            // Účet vznikne (nebo změní e-mail) s náhodným heslem, které nikdo nezná; člen si nastaví vlastní přes odkaz.
            var error = await SetAccountAsync(memberId, email, AccountSeeder.GeneratePassword());
            if (error is not null) return error;
        }
        return await _links.SendAsync(email, appUrl, isNew);
    }

    private async Task<string?> FindAccountEmailAsync(Guid memberId)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        return (await users.Users.FirstOrDefaultAsync(u => u.MemberId == memberId))?.Email;
    }

    public async Task<string?> GetAccountEmailAsync(Guid memberId)
    {
        if (await CallerRoleAsync() is not { } role || !Policies.IsStaff(role)) return null;
        await using var scope = _scopes.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        return (await users.Users.FirstOrDefaultAsync(u => u.MemberId == memberId))?.Email;
    }

    public async Task<string?> SetAccountAsync(Guid memberId, string email, string password)
    {
        var role = await CallerRoleAsync();
        if (role is null || !Policies.IsManage(role.Value)) return "Nemáte oprávnění spravovat účty.";

        email = email.Trim();
        if (!MailAddress.TryCreate(email, out var parsed) || parsed.Address != email) return "Zadejte platný e-mail.";

        var tenantId = _tenant.Current.Id;
        await using var db = await _factory.CreateDbContextAsync();
        var member = await db.Members.FirstOrDefaultAsync(m => m.Id == memberId && m.TenantId == tenantId);
        if (member is null) return "Člen neexistuje.";
        if (Policies.IsAdministrator(member.Role, member.IsAdmin) && !(await _auth.GetAuthenticationStateAsync()).User.IsAdministrator())
            return "Účet administrátora může měnit jen administrátor.";

        await using var scope = _scopes.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var user = await users.Users.FirstOrDefaultAsync(u => u.MemberId == memberId);
        IdentityResult result;

        if (user is null)
        {
            user = new AppUser { UserName = email, Email = email, EmailConfirmed = true, MemberId = memberId, TenantId = tenantId };
            result = await users.CreateAsync(user, password);
        }
        else
        {
            result = await users.SetUserNameAsync(user, email);
            if (result.Succeeded) result = await users.SetEmailAsync(user, email);
            if (result.Succeeded)
            {
                var token = await users.GeneratePasswordResetTokenAsync(user);
                result = await users.ResetPasswordAsync(user, token, password);
            }
        }

        if (!result.Succeeded) return string.Join(" ", result.Errors.Select(Translate));

        member.Email = email;
        await db.SaveChangesAsync();
        return null;
    }

    private async Task<MemberRole?> CallerRoleAsync() => (await _auth.GetAuthenticationStateAsync()).User.GetRole();

    private static string Translate(IdentityError e) => e.Code switch
    {
        "DuplicateUserName" or "DuplicateEmail" => "Tento e-mail už používá jiný účet.",
        "PasswordTooShort" => "Heslo je příliš krátké (minimum je 8 znaků).",
        "PasswordRequiresDigit" => "Heslo musí obsahovat číslici.",
        "PasswordRequiresLower" => "Heslo musí obsahovat malé písmeno.",
        _ => e.Description,
    };
}
