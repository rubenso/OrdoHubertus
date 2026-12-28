using System.Collections.Concurrent;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using OrdoHuberti.Shared.Services;

namespace OrdoHuberti.Web.Services;

/// <summary>Odkazy na nastavení hesla posílané e-mailem: pro nový účet i pro zapomenuté heslo.</summary>
public sealed class PasswordLinks
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(3);
    private static readonly TimeSpan Cooldown = TimeSpan.FromMinutes(2);

    private readonly IServiceScopeFactory _scopes;
    private readonly IWelcomeMailer _mailer;
    private readonly ILogger<PasswordLinks> _log;
    private readonly ConcurrentDictionary<string, DateTime> _lastSent = new(StringComparer.OrdinalIgnoreCase);

    public PasswordLinks(IServiceScopeFactory scopes, IWelcomeMailer mailer, ILogger<PasswordLinks> log)
    {
        _scopes = scopes;
        _mailer = mailer;
        _log = log;
    }

    public bool IsConfigured => _mailer.IsConfigured;

    /// <summary>Pošle odkaz uživateli s tímto e-mailem. Vrací chybu, nebo null; neexistující účet není chyba (nezjišťuje se, kdo účet má).</summary>
    public async Task<string?> SendAsync(string email, string appUrl, bool isNewAccount)
    {
        email = email.Trim();
        if (email.Length == 0) return null;
        if (!_mailer.IsConfigured) return "Odesílání e-mailů není na serveru nastavené.";

        // Odstup platí pro každou adresu stejně, aby se podle něj nedalo poznat, zda účet existuje.
        var now = DateTime.UtcNow;
        if (_lastSent.TryGetValue(email, out var last) && now - last < Cooldown)
            return "Odkaz byl odeslán před chvílí. Zkuste to znovu za dvě minuty.";
        foreach (var old in _lastSent.Where(kv => now - kv.Value >= Cooldown).Select(kv => kv.Key).ToList()) _lastSent.TryRemove(old, out _);
        _lastSent[email] = now;

        await using var scope = _scopes.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var user = await users.FindByEmailAsync(email);
        if (user is null)
        {
            _log.LogInformation("Žádost o odkaz na heslo pro neznámý e-mail.");
            return null;
        }

        var token = await users.GeneratePasswordResetTokenAsync(user);
        var link = Link(appUrl, user.Id, token);
        var baseUrl = Base(appUrl);

        var body = isNewAccount
            ? $"Dobrý den,{Environment.NewLine}{Environment.NewLine}" +
              $"byl vám vytvořen přístup do aplikace OrdoHuberti. Heslo si nastavíte na této adrese (odkaz platí {Lifetime.TotalDays:0} dny):{Environment.NewLine}{Environment.NewLine}" +
              $"{link}{Environment.NewLine}{Environment.NewLine}" +
              $"Poté se přihlásíte na {baseUrl}login e-mailem {user.Email}.{Environment.NewLine}"
            : $"Dobrý den,{Environment.NewLine}{Environment.NewLine}" +
              $"na adrese {baseUrl} byl vyžádán odkaz na nastavení hesla k aplikaci OrdoHuberti. Nové heslo nastavíte zde (odkaz platí {Lifetime.TotalDays:0} dny):{Environment.NewLine}{Environment.NewLine}" +
              $"{link}{Environment.NewLine}{Environment.NewLine}" +
              $"Pokud jste o to nežádali, tento e-mail ignorujte.{Environment.NewLine}";

        return await _mailer.SendMessageAsync(user.Email!, isNewAccount ? "Přístup do aplikace OrdoHuberti" : "Nastavení hesla – OrdoHuberti", body);
    }

    /// <summary>Rozbalí klíč z odkazu (id uživatele a token) na e-mail účtu a token; neplatný klíč vrací null.</summary>
    public async Task<(string Email, string Token)?> ResolveAsync(string? key)
    {
        if (string.IsNullOrEmpty(key)) return null;
        string text;
        try { text = System.Text.Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(key)); }
        catch (FormatException) { return null; }

        var split = text.IndexOf(':');
        if (split <= 0 || split == text.Length - 1) return null;

        await using var scope = _scopes.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var user = await users.FindByIdAsync(text[..split]);
        return user?.Email is null ? null : (user.Email, text[(split + 1)..]);
    }

    public async Task<IdentityResult> ResetAsync(string email, string token, string newPassword)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var user = await users.FindByEmailAsync(email);
        if (user is null) return IdentityResult.Failed(new IdentityError { Code = "InvalidToken" });
        var result = await users.ResetPasswordAsync(user, token, newPassword);
        if (result.Succeeded) await users.ResetAccessFailedCountAsync(user);
        return result;
    }

    public static string Translate(IdentityError e) => e.Code switch
    {
        "InvalidToken" => "Odkaz je neplatný nebo vypršel. Vyžádejte si nový.",
        "PasswordTooShort" => "Heslo je příliš krátké (minimum je 8 znaků).",
        "PasswordRequiresDigit" => "Heslo musí obsahovat číslici.",
        "PasswordRequiresLower" => "Heslo musí obsahovat malé písmeno.",
        _ => "Heslo se nepodařilo nastavit.",
    };

    private static string Base(string appUrl) => appUrl.EndsWith('/') ? appUrl : appUrl + "/";

    private static string Link(string appUrl, string userId, string token) =>
        $"{Base(appUrl)}nastavit-heslo?k={WebEncoders.Base64UrlEncode(System.Text.Encoding.UTF8.GetBytes(userId + ":" + token))}";
}
