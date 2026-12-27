using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using OrdoHuberti.Data;
using OrdoHuberti.Shared.Models;
using OrdoHuberti.Shared.Services;

namespace OrdoHuberti.Web.Services;

public sealed class ProfileException(string message) : Exception(message);

/// <summary>Údaje, které si člen smí upravit sám. Role, příspěvky, průkazy a e-mail (přihlašovací jméno) mění jen správce.</summary>
public sealed class ProfileInput
{
    public string FullName { get; set; } = "";
    public string? TitleBefore { get; set; }
    public string? TitleAfter { get; set; }
    public string? Phone { get; set; }
    public ContactChannel PreferredChannel { get; set; } = ContactChannel.Email;
    public bool AllowEmail { get; set; } = true;
    public bool AllowSms { get; set; }
    public bool AllowWhatsApp { get; set; }
    public bool AllowSignal { get; set; }
    public bool AllowMessenger { get; set; }
    public bool AllowTelegram { get; set; }
    public string? WhatsAppNumber { get; set; }
    public string? SignalNumber { get; set; }
    public string? MessengerUser { get; set; }
}

public sealed record ProfileView(ProfileInput Input, string? Email, MemberRole Role, bool IsManager, bool TelegramAvailable, bool TelegramLinked);

/// <summary>Odkaz na bota pro spárování Telegramu (platí do spárování nebo do vytvoření nového).</summary>
public sealed record TelegramLink(string Url, string BotName);

/// <summary>Kontakt člena, který povolil alespoň jeden kanál; odkazy jsou jen u povolených kanálů.</summary>
public sealed record MemberContact(Guid MemberId, string Name, MemberRole Role, ContactChannel Preferred, string? Email, string? Phone,
    string? WhatsAppLink, string? SignalLink, string? MessengerLink, bool AllowSms, bool Telegram);

/// <summary>Můj profil: člen vidí a upravuje jen sám sebe. Kontakty ostatních členů smí číst jen hospodář nebo předseda.</summary>
public sealed class MemberProfileService
{
    private readonly IDbContextFactory<AppDbContext> _factory;
    private readonly ITenantContext _tenant;
    private readonly TelegramService _telegram;

    public MemberProfileService(IDbContextFactory<AppDbContext> factory, ITenantContext tenant, TelegramService telegram)
    {
        _factory = factory;
        _tenant = tenant;
        _telegram = telegram;
    }

    private Guid RequireMemberId(ClaimsPrincipal principal)
    {
        if (principal.Identity?.IsAuthenticated != true || _tenant.Current.Id == Guid.Empty || principal.GetTenantId() != _tenant.Current.Id ||
            principal.GetMemberId() is not { } memberId)
            throw new UnauthorizedAccessException();
        return memberId;
    }

    public async Task<ProfileView> GetAsync(ClaimsPrincipal principal)
    {
        var memberId = RequireMemberId(principal);
        var tid = _tenant.Current.Id;
        await using var db = await _factory.CreateDbContextAsync();
        var m = await db.Members.AsNoTracking().SingleOrDefaultAsync(x => x.Id == memberId && x.TenantId == tid && !x.IsDeleted)
            ?? throw new UnauthorizedAccessException();
        var p = await db.MemberPreferences.AsNoTracking().SingleOrDefaultAsync(x => x.MemberId == memberId && x.TenantId == tid) ?? new MemberPreference();
        var input = new ProfileInput
        {
            FullName = m.FullName, TitleBefore = m.TitleBefore, TitleAfter = m.TitleAfter, Phone = m.Phone,
            PreferredChannel = p.PreferredChannel, AllowEmail = p.AllowEmail, AllowSms = p.AllowSms, AllowWhatsApp = p.AllowWhatsApp,
            AllowSignal = p.AllowSignal, AllowMessenger = p.AllowMessenger, AllowTelegram = p.AllowTelegram,
            WhatsAppNumber = p.WhatsAppNumber, SignalNumber = p.SignalNumber, MessengerUser = p.MessengerUser
        };
        return new ProfileView(input, m.Email, m.Role, Policies.IsManage(m.Role), _telegram.IsConfigured, p.TelegramChatId is not null);
    }

    /// <summary>Vytvoří jednorázový odkaz na bota. Člen ho otevře v Telegramu a stiskne Start.</summary>
    public async Task<TelegramLink> StartTelegramLinkAsync(ClaimsPrincipal principal)
    {
        var memberId = RequireMemberId(principal);
        var tid = _tenant.Current.Id;
        var bot = await _telegram.BotUsernameAsync() ?? throw new ProfileException("Telegram bot zatím není na serveru nastavený.");

        await using var db = await _factory.CreateDbContextAsync();
        if (!await db.Members.AnyAsync(x => x.Id == memberId && x.TenantId == tid && !x.IsDeleted)) throw new UnauthorizedAccessException();
        var p = await db.MemberPreferences.SingleOrDefaultAsync(x => x.MemberId == memberId && x.TenantId == tid);
        if (p is null)
        {
            p = new MemberPreference { TenantId = tid, MemberId = memberId };
            db.MemberPreferences.Add(p);
        }
        p.TelegramLinkCode = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(12)).ToLowerInvariant();
        p.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return new TelegramLink(ContactLinks.Telegram(bot, p.TelegramLinkCode), bot);
    }

    public async Task UnlinkTelegramAsync(ClaimsPrincipal principal)
    {
        var memberId = RequireMemberId(principal);
        var tid = _tenant.Current.Id;
        await using var db = await _factory.CreateDbContextAsync();
        var p = await db.MemberPreferences.SingleOrDefaultAsync(x => x.MemberId == memberId && x.TenantId == tid);
        if (p is null) return;
        p.TelegramChatId = null;
        p.TelegramLinkedAt = null;
        p.TelegramLinkCode = null;
        p.AllowTelegram = false;
        p.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
    }

    public async Task SaveAsync(ClaimsPrincipal principal, ProfileInput input)
    {
        var memberId = RequireMemberId(principal);
        var tid = _tenant.Current.Id;

        var name = input.FullName?.Trim() ?? "";
        if (name.Length == 0) throw new ProfileException("Jméno je povinné.");
        if (name.Length > 200) throw new ProfileException("Jméno je příliš dlouhé.");
        var titleBefore = Clean(input.TitleBefore, 50);
        var titleAfter = Clean(input.TitleAfter, 50);
        var phone = Clean(input.Phone, 30);
        if (!Enum.IsDefined(input.PreferredChannel)) throw new ProfileException("Neplatný preferovaný kanál.");

        var whatsapp = ParseNumber(input.WhatsAppNumber, "WhatsApp");
        var signal = ParseNumber(input.SignalNumber, "Signal");
        var messenger = ContactLinks.NormalizeMessengerUser(input.MessengerUser);
        if (!string.IsNullOrWhiteSpace(input.MessengerUser) && messenger is null)
            throw new ProfileException("Messenger: zadejte uživatelské jméno na Facebooku nebo odkaz m.me/jmeno (5 až 50 znaků, písmena, číslice a tečky).");

        // Kanál lze povolit jen s použitelným kontaktem, jinak by souhlas nic neznamenal.
        var fallback = ContactLinks.NormalizeNumber(phone);
        if (input.AllowWhatsApp && (whatsapp ?? fallback) is null) throw new ProfileException("WhatsApp: vyplňte číslo v mezinárodním tvaru (+420…), nebo telefon v osobních údajích.");
        if (input.AllowSignal && (signal ?? fallback) is null) throw new ProfileException("Signal: vyplňte číslo v mezinárodním tvaru (+420…), nebo telefon v osobních údajích.");
        if (input.AllowSms && fallback is null && string.IsNullOrWhiteSpace(phone)) throw new ProfileException("SMS: vyplňte telefon v osobních údajích.");
        if (input.AllowMessenger && messenger is null) throw new ProfileException("Messenger: vyplňte uživatelské jméno na Facebooku.");

        await using var db = await _factory.CreateDbContextAsync();
        var m = await db.Members.SingleOrDefaultAsync(x => x.Id == memberId && x.TenantId == tid && !x.IsDeleted)
            ?? throw new UnauthorizedAccessException();
        m.FullName = name;
        m.TitleBefore = titleBefore;
        m.TitleAfter = titleAfter;
        m.Phone = phone;

        var p = await db.MemberPreferences.SingleOrDefaultAsync(x => x.MemberId == memberId && x.TenantId == tid);
        if (input.AllowTelegram && p?.TelegramChatId is null) throw new ProfileException("Telegram: nejdřív ho propojte tlačítkem Propojit Telegram.");
        if (p is null)
        {
            p = new MemberPreference { TenantId = tid, MemberId = memberId };
            db.MemberPreferences.Add(p);
        }
        p.PreferredChannel = input.PreferredChannel;
        p.AllowEmail = input.AllowEmail;
        p.AllowSms = input.AllowSms;
        p.AllowWhatsApp = input.AllowWhatsApp;
        p.AllowSignal = input.AllowSignal;
        p.AllowMessenger = input.AllowMessenger;
        p.AllowTelegram = input.AllowTelegram;
        p.WhatsAppNumber = whatsapp;
        p.SignalNumber = signal;
        p.MessengerUser = messenger;
        p.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
    }

    public async Task<IReadOnlyList<MemberContact>> ContactsAsync(ClaimsPrincipal principal)
    {
        var memberId = RequireMemberId(principal);
        var tid = _tenant.Current.Id;
        await using var db = await _factory.CreateDbContextAsync();
        var me = await db.Members.AsNoTracking().SingleOrDefaultAsync(x => x.Id == memberId && x.TenantId == tid && !x.IsDeleted);
        if (me is null || !Policies.IsManage(me.Role)) throw new UnauthorizedAccessException();

        var members = await db.Members.AsNoTracking().Where(x => x.TenantId == tid && !x.IsDeleted).OrderBy(x => x.FullName).ToListAsync();
        var prefs = (await db.MemberPreferences.AsNoTracking().Where(x => x.TenantId == tid).ToListAsync()).ToDictionary(x => x.MemberId);

        var list = new List<MemberContact>();
        foreach (var m in members)
        {
            if (!prefs.TryGetValue(m.Id, out var p)) continue;
            var email = p.AllowEmail && !string.IsNullOrWhiteSpace(m.Email) ? m.Email : null;
            var phone = p.AllowSms && !string.IsNullOrWhiteSpace(m.Phone) ? m.Phone : null;
            var wa = p.AllowWhatsApp ? ContactLinks.WhatsApp(p.WhatsAppNumber ?? m.Phone) : null;
            var sg = p.AllowSignal ? ContactLinks.Signal(p.SignalNumber ?? m.Phone) : null;
            var ms = p.AllowMessenger ? ContactLinks.Messenger(p.MessengerUser) : null;
            var tg = p.AllowTelegram && p.TelegramChatId is not null;
            if (email is null && phone is null && wa is null && sg is null && ms is null && !tg) continue;
            list.Add(new MemberContact(m.Id, m.DisplayName, m.Role, p.PreferredChannel, email, phone, wa, sg, ms, phone is not null, tg));
        }
        return list;
    }

    private static string? Clean(string? value, int max)
    {
        var v = value?.Trim();
        if (string.IsNullOrEmpty(v)) return null;
        if (v.Length > max) throw new ProfileException($"Hodnota „{v[..Math.Min(v.Length, 20)]}…“ je příliš dlouhá (nejvýše {max} znaků).");
        return v;
    }

    private static string? ParseNumber(string? value, string channel)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        return ContactLinks.NormalizeNumber(value)
            ?? throw new ProfileException($"{channel}: číslo zadejte v mezinárodním tvaru, např. +420 777 123 456.");
    }
}
