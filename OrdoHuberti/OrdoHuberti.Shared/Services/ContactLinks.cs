using System.Text.RegularExpressions;

namespace OrdoHuberti.Shared.Services;

/// <summary>
/// Odkazy pro zahájení konverzace v komunikátorech. Nepoužívají žádné API ani přihlášení; otevřou aplikaci komunikátoru
/// u uživatele, který zprávu odešle sám.
/// </summary>
public static partial class ContactLinks
{
    [GeneratedRegex(@"^\+[1-9][0-9]{7,14}$")]
    private static partial Regex InternationalNumber();

    [GeneratedRegex(@"^[A-Za-z0-9.]{5,50}$")]
    private static partial Regex MessengerName();

    /// <summary>Vrátí telefonní číslo ve tvaru +4201234567…, nebo null, pokud číslo nejde jednoznačně určit.</summary>
    public static string? NormalizeNumber(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var digits = new string(value.Where(c => char.IsAsciiDigit(c) || c == '+').ToArray());
        if (digits.StartsWith("00", StringComparison.Ordinal)) digits = "+" + digits[2..];
        return InternationalNumber().IsMatch(digits) ? digits : null;
    }

    /// <summary>Vrátí uživatelské jméno pro Messenger (z jména nebo vloženého odkazu m.me / facebook.com), nebo null.</summary>
    public static string? NormalizeMessengerUser(string? value)
    {
        var v = value?.Trim();
        if (string.IsNullOrEmpty(v)) return null;
        foreach (var prefix in new[] { "https://", "http://" })
            if (v.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) v = v[prefix.Length..];
        foreach (var prefix in new[] { "www.facebook.com/", "facebook.com/", "m.me/", "fb.me/", "www.messenger.com/t/", "messenger.com/t/" })
            if (v.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) { v = v[prefix.Length..]; break; }
        v = v.Split('/', '?', '#')[0].TrimStart('@');
        return MessengerName().IsMatch(v) ? v : null;
    }

    public static string? WhatsApp(string? number, string? text = null)
    {
        var n = NormalizeNumber(number);
        if (n is null) return null;
        var url = "https://wa.me/" + n[1..];
        return string.IsNullOrWhiteSpace(text) ? url : url + "?text=" + Uri.EscapeDataString(text);
    }

    public static string? Signal(string? number)
    {
        var n = NormalizeNumber(number);
        return n is null ? null : "https://signal.me/#p/" + n;
    }

    public static string? Messenger(string? user)
    {
        var u = NormalizeMessengerUser(user);
        return u is null ? null : "https://m.me/" + u;
    }

    /// <summary>Odkaz sms:, který v telefonu otevře novú zprávu s předvyplněným textem.</summary>
    public static string? Sms(string? number, string? text = null)
    {
        var n = NormalizeNumber(number);
        if (n is null) return null;
        return string.IsNullOrWhiteSpace(text) ? "sms:" + n : "sms:" + n + "?body=" + Uri.EscapeDataString(text);
    }

    /// <summary>Odkaz na bota, který člena spáruje s jeho chatem (kód je jednorázový).</summary>
    public static string Telegram(string botUsername, string code) => "https://t.me/" + botUsername + "?start=" + code;
}
