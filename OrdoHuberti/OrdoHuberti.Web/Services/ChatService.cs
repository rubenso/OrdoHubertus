using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using OrdoHuberti.Data;
using OrdoHuberti.Shared.Models;
using OrdoHuberti.Shared.Services;

namespace OrdoHuberti.Web.Services;

/// <summary>Upozorní otevřené mapy, že přibyla zpráva, aby se obnovily hned a ne až při dalším dotazu.</summary>
public sealed class ChatNotifier
{
    public event Action<Guid>? Posted;
    public void Notify(Guid tenantId) => Posted?.Invoke(tenantId);
}

/// <summary>Zprávy mezi členy při honu. Odesílatele vždy určuje přihlášený uživatel, nikdy parametr od klienta.</summary>
public sealed class ChatService
{
    public const int MaxLength = 300;

    private static readonly TimeZoneInfo Prague = FindPrague();

    private readonly IDbContextFactory<AppDbContext> _factory;
    private readonly ITenantContext _tenant;
    private readonly ChatNotifier _notifier;

    public ChatService(IDbContextFactory<AppDbContext> factory, ITenantContext tenant, ChatNotifier notifier)
    {
        _factory = factory;
        _tenant = tenant;
        _notifier = notifier;
    }

    private static TimeZoneInfo FindPrague()
    {
        foreach (var id in new[] { "Europe/Prague", "Central European Standard Time" })
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); } catch (TimeZoneNotFoundException) { } catch (InvalidTimeZoneException) { }
        }
        return TimeZoneInfo.Utc;
    }

    /// <summary>Začátek dnešního dne podle pražského času, vyjádřený v UTC.</summary>
    public static DateTime TodayStartUtc()
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Prague).Date;
        return TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), Prague);
    }

    public static DateTime ToLocal(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Prague);

    private async Task<(Guid MemberId, MemberRole Role)> GetSenderAsync(AppDbContext db, ClaimsPrincipal principal)
    {
        var tid = _tenant.Current.Id;
        if (tid == Guid.Empty || principal.Identity?.IsAuthenticated != true || principal.GetTenantId() != tid || principal.GetMemberId() is not { } memberId)
            throw new UnauthorizedAccessException();
        var member = await db.Members.AsNoTracking().SingleOrDefaultAsync(m => m.Id == memberId && m.TenantId == tid);
        if (member is null || !Policies.IsFullMember(member.Role)) throw new UnauthorizedAccessException();
        return (member.Id, member.Role);
    }

    public async Task SendAsync(ClaimsPrincipal principal, Guid? toMemberId, string text, bool isCommand)
    {
        text = (text ?? "").Trim();
        if (text.Length == 0) throw new ValidationException("Napište text zprávy.");
        if (text.Length > MaxLength) throw new ValidationException($"Zpráva může mít nejvýše {MaxLength} znaků.");

        var tid = _tenant.Current.Id;
        await using var db = await _factory.CreateDbContextAsync();
        var (from, role) = await GetSenderAsync(db, principal);

        if (isCommand)
        {
            if (!Policies.IsManage(role)) throw new UnauthorizedAccessException();
            toMemberId = null;
        }
        else if (toMemberId is { } to)
        {
            if (to == from) throw new ValidationException("Zprávu nelze poslat sobě.");
            var ok = await db.Members.AnyAsync(m => m.Id == to && m.TenantId == tid && (m.Role == MemberRole.Member || m.Role == MemberRole.Manager ||
                m.Role == MemberRole.Chairman || m.Role == MemberRole.Treasurer || m.Role == MemberRole.Admin));
            if (!ok) throw new KeyNotFoundException("Příjemce nebyl nalezen.");
        }

        db.ChatMessages.Add(new ChatMessage { TenantId = tid, FromMemberId = from, ToMemberId = toMemberId, Text = text, IsCommand = isCommand, SentAt = DateTime.UtcNow });
        await db.SaveChangesAsync();

        // Zprávy starší než týden se mažou, aby tabulka nerostla.
        var cutoff = DateTime.UtcNow.AddDays(-7);
        await db.ChatMessages.Where(x => x.TenantId == tid && x.SentAt < cutoff).ExecuteDeleteAsync();
        _notifier.Notify(tid);
    }

    /// <summary>Dnešní zprávy, které uživatel poslal, dostal přímo, nebo které byly určeny všem.</summary>
    public async Task<IReadOnlyList<ChatLine>> GetTodayAsync(ClaimsPrincipal principal)
    {
        var tid = _tenant.Current.Id;
        await using var db = await _factory.CreateDbContextAsync();
        var (me, _) = await GetSenderAsync(db, principal);
        var since = TodayStartUtc();
        var rows = await (from c in db.ChatMessages.AsNoTracking()
                          where c.TenantId == tid && c.SentAt >= since && (c.ToMemberId == null || c.ToMemberId == me || c.FromMemberId == me)
                          orderby c.SentAt
                          select c).ToListAsync();
        var ids = rows.Select(r => r.FromMemberId).Concat(rows.Where(r => r.ToMemberId != null).Select(r => r.ToMemberId!.Value)).Distinct().ToList();
        var names = await db.Members.AsNoTracking().Where(m => m.TenantId == tid && ids.Contains(m.Id)).ToDictionaryAsync(m => m.Id, m => m.FullName);
        return rows.Select(r => new ChatLine(r.Id, r.FromMemberId, names.GetValueOrDefault(r.FromMemberId, "?"), r.ToMemberId,
            r.ToMemberId is { } t ? names.GetValueOrDefault(t, "?") : null, r.Text, r.IsCommand, r.SentAt)).ToList();
    }
}
