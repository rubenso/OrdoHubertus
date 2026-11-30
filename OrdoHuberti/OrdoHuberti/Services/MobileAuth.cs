using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using OrdoHuberti.Data;
using OrdoHuberti.Shared.Models;
using OrdoHuberti.Shared.Services;

namespace OrdoHuberti.Services;

/// <summary>Přihlášený uživatel zařízení podle profilu získaného ze serveru.</summary>
public sealed class MobileAuthStateProvider : AuthenticationStateProvider, IDisposable
{
    private readonly ApiClient _api;

    public MobileAuthStateProvider(ApiClient api)
    {
        _api = api;
        _api.ProfileChanged += OnProfileChanged;
    }

    public override async Task<AuthenticationState> GetAuthenticationStateAsync()
    {
        await _api.LoadAsync();
        var user = _api.IsSignedIn && _api.Profile is { } p ? p.ToPrincipal() : new ClaimsPrincipal(new ClaimsIdentity());
        return new AuthenticationState(user);
    }

    private void OnProfileChanged() => NotifyAuthenticationStateChanged(GetAuthenticationStateAsync());

    public void Dispose() => _api.ProfileChanged -= OnProfileChanged;
}

public sealed class MobileAuthService : IAuthService
{
    private const string LastEmailKey = "ordo.lastEmail";
    private static readonly TimeSpan LogoutSyncTimeout = TimeSpan.FromSeconds(10);

    private readonly ApiClient _api;
    private readonly LocalSyncStore _store;
    private readonly SyncCoordinator _sync;

    public MobileAuthService(ApiClient api, LocalSyncStore store, SyncCoordinator sync)
    {
        _api = api;
        _store = store;
        _sync = sync;
    }

    public bool SupportsInlineLogin => true;
    public string? ServerUrl => _api.ServerUrl;

    public async Task<string?> LoginAsync(string serverUrl, string email, string password)
    {
        var (profile, error) = await _api.AuthenticateAsync(serverUrl, email, password);
        if (profile is null) return error ?? "Přihlášení se nezdařilo.";

        // Data jiného uživatele nebo spolku v zařízení nezůstanou; po přihlášení se stáhne vše znovu podle oprávnění.
        var last = Preferences.Get(LastEmailKey, "");
        if (last.Length > 0 && !string.Equals(last, profile.Email, StringComparison.OrdinalIgnoreCase))
        {
            await _store.WipeAsync();
        }
        else
        {
            await _store.EnsureTenantAsync(profile.TenantId);
        }
        await _store.ResetAsync();
        Preferences.Set(LastEmailKey, profile.Email);
        await _api.CommitLoginAsync(profile);
        return null;
    }

    public async Task LogoutAsync()
    {
        // Co je odesláno na server, se z telefonu smaže; při výpadku spojení data zůstanou a odešlou se při příštím přihlášení.
        using var cts = new CancellationTokenSource(LogoutSyncTimeout);
        var result = await _sync.SyncAsync(cts.Token);
        if (result.Success) await _store.WipeAsync();
        await _api.SignOutAsync();
    }
}
