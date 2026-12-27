using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.EntityFrameworkCore;
using OrdoHuberti.Data;
using OrdoHuberti.Shared.Models;

namespace OrdoHuberti.Web.Services;

public sealed record HonitbaRow(Guid Id, string Name, string? GroundName, string? UhulCode, int Members, bool IsEnabled, bool MembersOnly);

/// <summary>Správa honiteb z webové administrace. Volající musí být administrátor – kontroluje se zde, ne jen v UI.</summary>
public sealed class HonitbyAdmin
{
    private readonly IDbContextFactory<AppDbContext> _factory;
    private readonly AuthenticationStateProvider _auth;
    private readonly TenantDirectory _directory;
    private readonly DemoOptions _demo;

    public HonitbyAdmin(IDbContextFactory<AppDbContext> factory, AuthenticationStateProvider auth, TenantDirectory directory, DemoOptions demo)
    {
        _factory = factory;
        _auth = auth;
        _directory = directory;
        _demo = demo;
    }

    // V demu by hospodář viděl a měnil cizí ukázkové honitby, proto je správa honiteb vypnutá.
    public async Task<IReadOnlyList<HonitbaRow>> ListAsync()
    {
        if (_demo.Enabled || !await IsAdminAsync()) return [];
        await using var db = await _factory.CreateDbContextAsync();
        var tenants = await db.Tenants.AsNoTracking().OrderBy(t => t.Name).ToListAsync();
        var members = await db.Members.AsNoTracking().GroupBy(m => m.TenantId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count);
        var grounds = (await db.Grounds.AsNoTracking().ToListAsync()).GroupBy(g => g.TenantId).ToDictionary(g => g.Key, g => g.OrderBy(x => x.Name).First());
        return tenants.Select(t =>
        {
            grounds.TryGetValue(t.Id, out var ground);
            return new HonitbaRow(t.Id, t.Name, ground?.Name, ground?.UhulCode, members.GetValueOrDefault(t.Id), t.IsEnabled, t.MembersOnly);
        }).ToList();
    }

    /// <summary>Změní dostupnost honitby; UpdatedAt zůstává, protože podle něj se určuje výchozí honitba.</summary>
    public async Task<string?> SetAccessAsync(Guid id, bool isEnabled, bool membersOnly)
    {
        if (_demo.Enabled || !await IsAdminAsync()) return "Honitby může spravovat jen administrátor.";
        await using var db = await _factory.CreateDbContextAsync();
        var tenant = await db.Tenants.FirstOrDefaultAsync(t => t.Id == id);
        if (tenant is null) return "Honitba neexistuje.";
        tenant.IsEnabled = isEnabled;
        tenant.MembersOnly = membersOnly;
        await db.SaveChangesAsync();
        _directory.Invalidate();
        return null;
    }

    /// <summary>Doplní testovací data jen do vývojové honitby; výsledek je zpráva pro uživatele.</summary>
    public async Task<string> SeedTestDataAsync(Guid id)
    {
        if (_demo.Enabled || !await IsAdminAsync()) return "Honitby může spravovat jen administrátor.";
        await using var db = await _factory.CreateDbContextAsync();
        var tenant = await db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id);
        if (tenant is null) return "Honitba neexistuje.";
        if (tenant.Name != DatabaseSeeder.DefaultHonitbaName) return "Testovací data lze doplnit jen do vývojové honitby.";
        try
        {
            return TestDataSeeder.Seed(_factory, id).Message;
        }
        catch (Exception ex)
        {
            return "Doplnění testovacích dat selhalo: " + ex.GetBaseException().Message;
        }
    }

    private async Task<bool> IsAdminAsync() => (await _auth.GetAuthenticationStateAsync()).User.IsAdministrator();
}
