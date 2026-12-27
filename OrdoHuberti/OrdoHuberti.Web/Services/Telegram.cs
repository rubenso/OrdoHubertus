using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OrdoHuberti.Data;

namespace OrdoHuberti.Web.Services;

/// <summary>Nastavení Telegram bota; hodnoty se berou ze sekce "Telegram" (v Azure Telegram__BotToken). Token vytvoří BotFather.</summary>
public sealed class TelegramOptions
{
    public string? BotToken { get; set; }
}

/// <summary>
/// Odesílání zpráv přes Telegram Bot API. Bot smí psát jen tomu, kdo mu sám napsal (stiskl Start), proto se členové
/// párují jednorázovým kódem v odkazu t.me/bot?start=kód (viz <see cref="TelegramLinkWorker"/>).
/// </summary>
public sealed class TelegramService
{
    private const int MaxLength = 4000;

    // Vlastní HttpClient bez IHttpClientFactory: token je součástí adresy a nesmí se dostat do logů požadavků.
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(45) };
    private readonly string? _token;
    private readonly ILogger<TelegramService> _log;
    private string? _username;

    public TelegramService(IConfiguration config, ILogger<TelegramService> log)
    {
        _token = config.GetSection("Telegram").Get<TelegramOptions>()?.BotToken?.Trim();
        _log = log;
    }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_token);

    private string Url(string method) => $"https://api.telegram.org/bot{_token}/{method}";

    /// <summary>Uživatelské jméno bota (bez @), nebo null, když bot není nastavený nebo nejde zjistit.</summary>
    public async Task<string?> BotUsernameAsync()
    {
        if (!IsConfigured) return null;
        if (_username is not null) return _username;
        try
        {
            using var doc = await CallAsync("getMe", new { }, CancellationToken.None);
            if (doc is not null && doc.RootElement.TryGetProperty("result", out var r) && r.TryGetProperty("username", out var u))
                _username = u.GetString();
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            _log.LogWarning("Telegram: uživatelské jméno bota se nepodařilo zjistit ({Type}).", e.GetType().Name);
        }
        return _username;
    }

    /// <summary>Odešle zprávu do chatu. Vrací chybu, nebo null.</summary>
    public async Task<string?> SendAsync(long chatId, string text, CancellationToken ct = default)
    {
        if (!IsConfigured) return "Telegram bot není na serveru nastavený.";
        if (text.Length > MaxLength) text = text[..MaxLength] + "…";
        try
        {
            using var response = await _http.PostAsJsonAsync(Url("sendMessage"), new { chat_id = chatId, text, disable_web_page_preview = true }, ct);
            if (response.IsSuccessStatusCode) return null;
            return response.StatusCode switch
            {
                System.Net.HttpStatusCode.Forbidden => "Člen bota zablokoval nebo zrušil spárování.",
                System.Net.HttpStatusCode.BadRequest => "Telegram zprávu odmítl (chat neexistuje nebo je text neplatný).",
                _ => "Telegram vrátil chybu " + (int)response.StatusCode + "."
            };
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            _log.LogWarning("Telegram: odeslání selhalo ({Type}).", e.GetType().Name);
            return "Telegram není dostupný.";
        }
    }

    /// <summary>Zavolá metodu Bot API a vrátí odpověď, nebo null, pokud Telegram vrátil chybu.</summary>
    internal async Task<JsonDocument?> CallAsync(string method, object payload, CancellationToken ct)
    {
        using var response = await _http.PostAsJsonAsync(Url(method), payload, ct);
        if (!response.IsSuccessStatusCode) return null;
        return await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
    }
}

/// <summary>
/// Čte zprávy zaslané botovi (dlouhý dotaz getUpdates, bez veřejné adresy a webhooku). Zpráva „/start kód“ spáruje člena
/// s jeho chatem; „/stop“ spárování zruší. Na jiné zprávy odpoví stručnou nápovědou.
/// </summary>
public sealed class TelegramLinkWorker : BackgroundService
{
    private readonly TelegramService _bot;
    private readonly IDbContextFactory<AppDbContext> _factory;
    private readonly ILogger<TelegramLinkWorker> _log;

    public TelegramLinkWorker(TelegramService bot, IDbContextFactory<AppDbContext> factory, ILogger<TelegramLinkWorker> log)
    {
        _bot = bot;
        _factory = factory;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_bot.IsConfigured) return;
        long offset = 0;
        var failures = 0;
        // Odpojí případný webhook, jinak getUpdates nefunguje.
        try { (await _bot.CallAsync("deleteWebhook", new { }, stoppingToken))?.Dispose(); } catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var doc = await _bot.CallAsync("getUpdates", new { offset, timeout = 25, allowed_updates = new[] { "message" } }, stoppingToken);
                if (doc is null)
                {
                    // Např. 409, když běží druhá instance aplikace; zkusíme to později.
                    failures++;
                    await Task.Delay(TimeSpan.FromSeconds(Math.Min(60, 5 * failures)), stoppingToken);
                    continue;
                }
                failures = 0;
                foreach (var update in doc.RootElement.GetProperty("result").EnumerateArray())
                {
                    offset = update.GetProperty("update_id").GetInt64() + 1;
                    if (update.TryGetProperty("message", out var message)) await HandleAsync(message, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
            {
                failures++;
                _log.LogWarning("Telegram: čtení zpráv selhalo ({Type}).", e.GetType().Name);
                try { await Task.Delay(TimeSpan.FromSeconds(Math.Min(60, 5 * failures)), stoppingToken); } catch (OperationCanceledException) { break; }
            }
        }
    }

    private async Task HandleAsync(JsonElement message, CancellationToken ct)
    {
        if (!message.TryGetProperty("chat", out var chat) || chat.GetProperty("type").GetString() != "private") return;
        var chatId = chat.GetProperty("id").GetInt64();
        var text = message.TryGetProperty("text", out var t) ? t.GetString()?.Trim() ?? "" : "";

        string reply;
        if (text.StartsWith("/start", StringComparison.OrdinalIgnoreCase) && text.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries) is { Length: 2 } parts)
            reply = await LinkAsync(parts[1].Trim(), chatId);
        else if (text.Equals("/stop", StringComparison.OrdinalIgnoreCase))
            reply = await UnlinkAsync(chatId);
        else
            reply = "Tento bot posílá zprávy z aplikace OrdoHuberti. Propojení vytvoříte v aplikaci: Administrace → Můj profil → Komunikace → Telegram. Zprávy zastavíte příkazem /stop.";

        await _bot.SendAsync(chatId, reply, ct);
    }

    private async Task<string> LinkAsync(string code, long chatId)
    {
        if (code.Length is < 8 or > 40) return "Odkaz není platný. V aplikaci OrdoHuberti si vytvořte nový.";
        await using var db = await _factory.CreateDbContextAsync();
        var p = await db.MemberPreferences.SingleOrDefaultAsync(x => x.TelegramLinkCode == code);
        if (p is null) return "Odkaz už byl použit nebo vypršel. V aplikaci OrdoHuberti si vytvořte nový.";

        // Jeden chat patří nejvýše jednomu členovi (jinak by zprávy mohl číst cizí člen).
        var others = await db.MemberPreferences.Where(x => x.TelegramChatId == chatId && x.Id != p.Id).ToListAsync();
        foreach (var o in others) { o.TelegramChatId = null; o.TelegramLinkedAt = null; o.AllowTelegram = false; }

        p.TelegramChatId = chatId;
        p.TelegramLinkedAt = DateTime.UtcNow;
        p.TelegramLinkCode = null;
        p.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return "Hotovo, Telegram je propojený s OrdoHuberti. V aplikaci v Můj profil zaškrtněte Telegram a uložte. Zprávy zastavíte příkazem /stop.";
    }

    private async Task<string> UnlinkAsync(long chatId)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var list = await db.MemberPreferences.Where(x => x.TelegramChatId == chatId).ToListAsync();
        foreach (var p in list) { p.TelegramChatId = null; p.TelegramLinkedAt = null; p.AllowTelegram = false; p.UpdatedAt = DateTime.UtcNow; }
        await db.SaveChangesAsync();
        return list.Count > 0 ? "Spárování zrušeno, zprávy už nebudu posílat." : "Tento chat není s žádným členem spárovaný.";
    }
}
