using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using OrdoHuberti.Data;
using OrdoHuberti.Shared.Models;
using OrdoHuberti.Shared.Services;

namespace OrdoHuberti.Web.Services;

public sealed class MessagingException(string message) : Exception(message);

/// <summary>Jak se zpráva členovi doručí: kanál, nebo důvod, proč nejde (Channel je pak null).</summary>
public sealed record PlannedRecipient(Guid MemberId, string Name, MemberRole Role, ContactChannel? Channel, string? Reason);

/// <summary>Zpráva, kterou musí odesílatel dokončit ručně: odkaz otevře komunikátor, text se případně zkopíruje do schránky.</summary>
public sealed record ManualMessage(Guid LogId, Guid MemberId, string Name, ContactChannel Channel, string Link, string? CopyText);

public sealed record FailedMessage(string Name, ContactChannel Channel, string Error);

public sealed record SendResult(Guid BatchId, int Sent, IReadOnlyList<ManualMessage> Manual, IReadOnlyList<FailedMessage> Failed, IReadOnlyList<string> Skipped);

public sealed record MessageLogRow(Guid Id, Guid BatchId, DateTime CreatedAt, string MemberName, ContactChannel Channel, MessageStatus Status, string? Subject, string? Detail);

/// <summary>
/// Hromadná zpráva členům podle jejich preferovaného kanálu. E-mail a Telegram se odešlou přímo; WhatsApp, Signal, Messenger a SMS
/// nemají použitelné rozhraní, proto aplikace připraví odkaz a odesílatel zprávu odešle jedním klepnutím. Respektuje se souhlas člena
/// (AllowX): kanál, který člen nepovolil, se nikdy nepoužije. Jen pro hospodáře a předsedu.
/// </summary>
public sealed class BulkMessageService
{
    // Pořadí náhradních kanálů, když preferovaný kanál člena nejde použít.
    private static readonly ContactChannel[] Fallback =
        [ContactChannel.Email, ContactChannel.Telegram, ContactChannel.WhatsApp, ContactChannel.Signal, ContactChannel.Messenger, ContactChannel.Sms];

    private readonly IDbContextFactory<AppDbContext> _factory;
    private readonly ITenantContext _tenant;
    private readonly IWelcomeMailer _mailer;
    private readonly TelegramService _telegram;

    public BulkMessageService(IDbContextFactory<AppDbContext> factory, ITenantContext tenant, IWelcomeMailer mailer, TelegramService telegram)
    {
        _factory = factory;
        _tenant = tenant;
        _mailer = mailer;
        _telegram = telegram;
    }

    public bool EmailAvailable => _mailer.IsConfigured;
    public bool TelegramAvailable => _telegram.IsConfigured;

    private async Task<Guid> RequireManagerAsync(ClaimsPrincipal principal, AppDbContext db)
    {
        if (principal.Identity?.IsAuthenticated != true || _tenant.Current.Id == Guid.Empty || principal.GetTenantId() != _tenant.Current.Id ||
            principal.GetMemberId() is not { } memberId)
            throw new UnauthorizedAccessException();
        var tid = _tenant.Current.Id;
        var me = await db.Members.AsNoTracking().SingleOrDefaultAsync(x => x.Id == memberId && x.TenantId == tid && !x.IsDeleted);
        if (me is null || !Policies.IsManage(me.Role)) throw new UnauthorizedAccessException();
        return memberId;
    }

    /// <summary>Vrátí kontakt pro kanál, nebo null, pokud kanál člen nepovolil nebo chybí údaj.</summary>
    private string? Address(ContactChannel channel, Member m, MemberPreference p) => channel switch
    {
        ContactChannel.Email => p.AllowEmail && _mailer.IsConfigured && !string.IsNullOrWhiteSpace(m.Email) ? m.Email!.Trim() : null,
        ContactChannel.Telegram => p.AllowTelegram && _telegram.IsConfigured && p.TelegramChatId is { } id ? id.ToString() : null,
        ContactChannel.WhatsApp => p.AllowWhatsApp ? ContactLinks.NormalizeNumber(p.WhatsAppNumber ?? m.Phone) : null,
        ContactChannel.Signal => p.AllowSignal ? ContactLinks.NormalizeNumber(p.SignalNumber ?? m.Phone) : null,
        ContactChannel.Messenger => p.AllowMessenger ? ContactLinks.NormalizeMessengerUser(p.MessengerUser) : null,
        ContactChannel.Sms => p.AllowSms ? ContactLinks.NormalizeNumber(m.Phone) : null,
        _ => null
    };

    /// <summary>Kanál podle preference; když nejde, první použitelný náhradní.</summary>
    private (ContactChannel Channel, string Address)? Resolve(Member m, MemberPreference p)
    {
        foreach (var c in new[] { p.PreferredChannel }.Concat(Fallback))
            if (Address(c, m, p) is { } a) return (c, a);
        return null;
    }

    private static string NoContactReason(Member m, MemberPreference p) =>
        p.AllowEmail && string.IsNullOrWhiteSpace(m.Email) && !p.AllowWhatsApp && !p.AllowSignal && !p.AllowMessenger && !p.AllowTelegram && !p.AllowSms
            ? "chybí e-mail"
            : "žádný povolený kanál s použitelným kontaktem";

    private async Task<(List<Member> Members, Dictionary<Guid, MemberPreference> Prefs)> LoadAsync(AppDbContext db)
    {
        var tid = _tenant.Current.Id;
        var members = await db.Members.AsNoTracking().Where(x => x.TenantId == tid && !x.IsDeleted).OrderBy(x => x.FullName).ToListAsync();
        var prefs = (await db.MemberPreferences.AsNoTracking().Where(x => x.TenantId == tid).ToListAsync()).ToDictionary(x => x.MemberId);
        return (members, prefs);
    }

    /// <summary>Náhled: jak by se zpráva doručila jednotlivým členům.</summary>
    public async Task<IReadOnlyList<PlannedRecipient>> PreviewAsync(ClaimsPrincipal principal)
    {
        await using var db = await _factory.CreateDbContextAsync();
        await RequireManagerAsync(principal, db);
        var (members, prefs) = await LoadAsync(db);
        var list = new List<PlannedRecipient>();
        foreach (var m in members)
        {
            var p = prefs.GetValueOrDefault(m.Id) ?? new MemberPreference();
            var r = Resolve(m, p);
            list.Add(r is { } x
                ? new PlannedRecipient(m.Id, m.DisplayName, m.Role, x.Channel, null)
                : new PlannedRecipient(m.Id, m.DisplayName, m.Role, null, NoContactReason(m, p)));
        }
        return list;
    }

    /// <summary>V textu se nahradí {jmeno} jménem člena.</summary>
    private static string Personalize(string text, Member m) => text.Replace("{jmeno}", m.FullName, StringComparison.OrdinalIgnoreCase);

    public async Task<SendResult> SendAsync(ClaimsPrincipal principal, IReadOnlyCollection<Guid> memberIds, string subject, string body)
    {
        subject = subject?.Trim() ?? "";
        body = body?.Trim() ?? "";
        if (subject.Length == 0) throw new MessagingException("Vyplňte předmět.");
        if (subject.Length > 200) throw new MessagingException("Předmět je příliš dlouhý (nejvýše 200 znaků).");
        if (body.Length == 0) throw new MessagingException("Vyplňte text zprávy.");
        if (body.Length > 3500) throw new MessagingException("Text je příliš dlouhý (nejvýše 3500 znaků).");
        if (memberIds.Count == 0) throw new MessagingException("Vyberte alespoň jednoho člena.");

        await using var db = await _factory.CreateDbContextAsync();
        var senderId = await RequireManagerAsync(principal, db);
        var tid = _tenant.Current.Id;
        var (members, prefs) = await LoadAsync(db);
        var selected = members.Where(m => memberIds.Contains(m.Id)).ToList();
        if (selected.Count == 0) throw new MessagingException("Vybraní členové nebyli nalezeni.");

        var batch = Guid.NewGuid();
        var sent = 0;
        var manual = new List<ManualMessage>();
        var failed = new List<FailedMessage>();
        var skipped = new List<string>();
        var logs = new List<MessageLog>();

        MessageLog Log(Member m, ContactChannel c, MessageStatus s, string? detail = null)
        {
            var l = new MessageLog { TenantId = tid, BatchId = batch, SentByMemberId = senderId, MemberId = m.Id, Channel = c, Status = s, Subject = subject, Detail = detail };
            logs.Add(l);
            return l;
        }

        foreach (var m in selected)
        {
            var p = prefs.GetValueOrDefault(m.Id) ?? new MemberPreference();
            if (Resolve(m, p) is not { } target)
            {
                var reason = NoContactReason(m, p);
                skipped.Add($"{m.DisplayName} ({reason})");
                Log(m, p.PreferredChannel, MessageStatus.Skipped, reason);
                continue;
            }

            var text = Personalize(body, m);
            switch (target.Channel)
            {
                case ContactChannel.Email:
                {
                    var err = await _mailer.SendMessageAsync(target.Address, subject, text);
                    if (err is null) { sent++; Log(m, target.Channel, MessageStatus.Sent); }
                    else { failed.Add(new FailedMessage(m.DisplayName, target.Channel, err)); Log(m, target.Channel, MessageStatus.Failed, Trim(err)); }
                    break;
                }
                case ContactChannel.Telegram:
                {
                    var err = await _telegram.SendAsync(long.Parse(target.Address), subject + "\n\n" + text);
                    if (err is null) { sent++; Log(m, target.Channel, MessageStatus.Sent); }
                    else { failed.Add(new FailedMessage(m.DisplayName, target.Channel, err)); Log(m, target.Channel, MessageStatus.Failed, Trim(err)); }
                    break;
                }
                default:
                {
                    var full = subject + "\n\n" + text;
                    // WhatsApp a SMS přijmou text v odkazu; Signal a Messenger ne, text se zkopíruje do schránky.
                    var (link, copy) = target.Channel switch
                    {
                        ContactChannel.WhatsApp => (ContactLinks.WhatsApp(target.Address, full)!, (string?)null),
                        ContactChannel.Sms => (ContactLinks.Sms(target.Address, full)!, null),
                        ContactChannel.Signal => (ContactLinks.Signal(target.Address)!, full),
                        _ => (ContactLinks.Messenger(target.Address)!, full)
                    };
                    var l = Log(m, target.Channel, MessageStatus.Manual);
                    manual.Add(new ManualMessage(l.Id, m.Id, m.DisplayName, target.Channel, link, copy));
                    break;
                }
            }
        }

        db.MessageLogs.AddRange(logs);
        await db.SaveChangesAsync();
        return new SendResult(batch, sent, manual, failed, skipped);
    }

    /// <summary>Odesílatel potvrdí, že zprávu v komunikátoru odeslal.</summary>
    public async Task MarkDoneAsync(ClaimsPrincipal principal, Guid logId)
    {
        await using var db = await _factory.CreateDbContextAsync();
        await RequireManagerAsync(principal, db);
        var tid = _tenant.Current.Id;
        var l = await db.MessageLogs.SingleOrDefaultAsync(x => x.Id == logId && x.TenantId == tid && x.Status == MessageStatus.Manual);
        if (l is null) return;
        l.Status = MessageStatus.ManualDone;
        await db.SaveChangesAsync();
    }

    public async Task<IReadOnlyList<MessageLogRow>> HistoryAsync(ClaimsPrincipal principal, int take = 200)
    {
        await using var db = await _factory.CreateDbContextAsync();
        await RequireManagerAsync(principal, db);
        var tid = _tenant.Current.Id;
        var rows = await db.MessageLogs.AsNoTracking().Where(x => x.TenantId == tid).OrderByDescending(x => x.CreatedAt).Take(take).ToListAsync();
        var ids = rows.Select(r => r.MemberId).Distinct().ToList();
        var names = await db.Members.AsNoTracking().Where(x => x.TenantId == tid && ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.DisplayName);
        return rows.Select(r => new MessageLogRow(r.Id, r.BatchId, r.CreatedAt, names.GetValueOrDefault(r.MemberId) ?? "(odebraný člen)", r.Channel, r.Status, r.Subject, r.Detail)).ToList();
    }

    private static string Trim(string s) => s.Length <= 300 ? s : s[..300];
}
