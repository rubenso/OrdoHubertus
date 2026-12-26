using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using OrdoHuberti.Shared.Models;

namespace OrdoHuberti.Services;

public sealed class ApiException : Exception
{
    public HttpStatusCode Status { get; }

    public ApiException(HttpStatusCode status, string message) : base(message) => Status = status;
}

/// <summary>Klient REST API serveru: přihlášení, obnova tokenu a synchronizace. Tokeny jsou v zabezpečeném úložišti zařízení.</summary>
public sealed class ApiClient
{
    private const string ServerKey = "ordo.server";
    private const string AccessKey = "ordo.access";
    private const string RefreshKey = "ordo.refresh";
    private const string ProfileKey = "ordo.profile";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _http;
    private readonly SemaphoreSlim _loadGate = new(1, 1);
    private readonly SemaphoreSlim _refreshGate = new(1, 1);
    private bool _loaded;
    private string? _access;
    private string? _refresh;
    private UserProfile? _profile;

    public ApiClient()
    {
        var handler = new HttpClientHandler();
#if DEBUG
        // Vývojový certifikát místního serveru není na zařízení důvěryhodný; jen v ladicím sestavení.
        handler.ServerCertificateCustomValidationCallback = (_, _, _, _) => true;
#endif
        _http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(60) };
    }

    public string? ServerUrl => Preferences.Get(ServerKey, "") is { Length: > 0 } s ? s : null;
    public UserProfile? Profile => _profile;
    public bool IsSignedIn => _profile is not null && _access is not null;

    /// <summary>Změnilo se přihlášení nebo profil (role, spolek).</summary>
    public event Action? ProfileChanged;

    public async Task LoadAsync()
    {
        if (_loaded) return;
        await _loadGate.WaitAsync();
        try
        {
            if (_loaded) return;
            try
            {
                _access = await SecureStorage.Default.GetAsync(AccessKey);
                _refresh = await SecureStorage.Default.GetAsync(RefreshKey);
                var profile = await SecureStorage.Default.GetAsync(ProfileKey);
                _profile = string.IsNullOrEmpty(profile) ? null : JsonSerializer.Deserialize<UserProfile>(profile, Json);
            }
            catch (Exception)
            {
                // Poškozené nebo nedostupné úložiště: uživatel se přihlásí znovu.
                _access = _refresh = null;
                _profile = null;
                ClearStorage();
            }
            _loaded = true;
        }
        finally
        {
            _loadGate.Release();
        }
    }

    public static string? NormalizeServerUrl(string? input, out string? error)
    {
        error = null;
        var text = (input ?? "").Trim();
        if (text.Length == 0)
        {
            error = "Zadejte adresu serveru.";
            return null;
        }
        if (!text.Contains("://")) text = "https://" + text;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            error = "Adresa serveru není platná.";
            return null;
        }
#if !DEBUG
        if (uri.Scheme != Uri.UriSchemeHttps)
        {
            error = "Server musí používat zabezpečené připojení (https).";
            return null;
        }
#endif
        return uri.GetLeftPart(UriPartial.Path).TrimEnd('/') + "/";
    }

    /// <summary>Ověří přihlášení a vrátí profil; uživatel se zatím nepovažuje za přihlášeného (to udělá <see cref="CommitLoginAsync"/>).</summary>
    public async Task<(UserProfile? Profile, string? Error)> AuthenticateAsync(string serverUrl, string email, string password)
    {
        await LoadAsync();
        var baseUrl = NormalizeServerUrl(serverUrl, out var urlError);
        if (baseUrl is null) return (null, urlError);
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrEmpty(password)) return (null, "Zadejte e-mail a heslo.");

        try
        {
            using var resp = await _http.PostAsJsonAsync(new Uri(new Uri(baseUrl), "api/auth/login"),
                new LoginRequest { Email = email.Trim(), Password = password }, Json);
            if (resp.StatusCode == HttpStatusCode.Unauthorized) return (null, "Nesprávný e-mail nebo heslo.");
            if (resp.StatusCode == HttpStatusCode.TooManyRequests) return (null, "Účet je dočasně zamčen kvůli opakovaným chybným pokusům. Zkuste to později.");
            if (!resp.IsSuccessStatusCode) return (null, $"Server odpověděl chybou ({(int)resp.StatusCode}).");

            var tokens = await resp.Content.ReadFromJsonAsync<TokenResponse>(Json);
            if (tokens?.AccessToken is null || tokens.RefreshToken is null) return (null, "Server vrátil neplatnou odpověď.");

            Preferences.Set(ServerKey, baseUrl);
            _access = tokens.AccessToken;
            _refresh = tokens.RefreshToken;
            _profile = null;
            _loaded = true;

            try
            {
                var profile = await SendAsync<UserProfile>(HttpMethod.Get, "api/me", null, CancellationToken.None);
                return (profile, null);
            }
            catch (ApiException ex) when (ex.Status == HttpStatusCode.Forbidden)
            {
                DropSession();
                return (null, "Účet není přiřazen k členovi spolku nebo k jinému spolku než server.");
            }
        }
        catch (HttpRequestException)
        {
            DropSession();
            return (null, "Server není dostupný. Zkontrolujte adresu a připojení.");
        }
        catch (TaskCanceledException)
        {
            DropSession();
            return (null, "Server neodpovídá.");
        }
        catch (ApiException ex)
        {
            DropSession();
            return (null, ex.Message);
        }
    }

    public async Task CommitLoginAsync(UserProfile profile)
    {
        _profile = profile;
        await PersistAsync();
        ProfileChanged?.Invoke();
    }

    public async Task SignOutAsync()
    {
        DropSession();
        ProfileChanged?.Invoke();
        await Task.CompletedTask;
    }

    /// <summary>Načte aktuální profil ze serveru (změna role nebo spolku). Při změně vyvolá <see cref="ProfileChanged"/>.</summary>
    public async Task RefreshProfileAsync(CancellationToken ct)
    {
        var fresh = await SendAsync<UserProfile>(HttpMethod.Get, "api/me", null, ct);
        if (_profile is null || JsonSerializer.Serialize(fresh, Json) != JsonSerializer.Serialize(_profile, Json))
        {
            _profile = fresh;
            await PersistAsync();
            ProfileChanged?.Invoke();
        }
    }

    public Task<SyncResponse> SyncAsync(SyncRequest request, CancellationToken ct) =>
        SendAsync<SyncResponse>(HttpMethod.Post, "api/sync", request, ct);

    /// <summary>Nahraje fotografii úlovku a vrátí stav serveru. Chyba spojení se šíří výjimkou.</summary>
    public Task<HttpStatusCode> UploadPhotoAsync(HarvestPhoto photo, CancellationToken ct) =>
        SendStatusAsync(HttpMethod.Put, $"api/photos/{photo.Id}", photo, ct);

    public Task<HttpStatusCode> DeletePhotoAsync(Guid photoId, CancellationToken ct) =>
        SendStatusAsync(HttpMethod.Delete, $"api/photos/{photoId}", null, ct);

    private async Task<HttpStatusCode> SendStatusAsync(HttpMethod method, string path, object? body, CancellationToken ct)
    {
        await LoadAsync();
        if (ServerUrl is not { } server || _access is null) throw new ApiException(HttpStatusCode.Unauthorized, "Nejste přihlášeni.");

        for (var attempt = 0; ; attempt++)
        {
            var token = _access;
            using var req = new HttpRequestMessage(method, new Uri(new Uri(server), path));
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (body is not null) req.Content = JsonContent.Create(body, body.GetType(), options: Json);

            using var resp = await _http.SendAsync(req, ct);
            if (resp.StatusCode == HttpStatusCode.Unauthorized && attempt == 0 && await RefreshTokenAsync(token, ct)) continue;
            if (resp.StatusCode == HttpStatusCode.Unauthorized) throw new ApiException(HttpStatusCode.Unauthorized, "Server odmítl přihlášení.");
            if ((int)resp.StatusCode >= 500) throw new ApiException(resp.StatusCode, $"Server odpověděl chybou ({(int)resp.StatusCode}).");
            return resp.StatusCode;
        }
    }

    private async Task<T> SendAsync<T>(HttpMethod method, string path, object? body, CancellationToken ct)
    {
        await LoadAsync();
        if (ServerUrl is not { } server || _access is null) throw new ApiException(HttpStatusCode.Unauthorized, "Nejste přihlášeni.");

        for (var attempt = 0; ; attempt++)
        {
            var token = _access;
            using var req = new HttpRequestMessage(method, new Uri(new Uri(server), path));
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (body is not null) req.Content = JsonContent.Create(body, body.GetType(), options: Json);

            using var resp = await _http.SendAsync(req, ct);
            if (resp.StatusCode == HttpStatusCode.Unauthorized && attempt == 0)
            {
                if (await RefreshTokenAsync(token, ct)) continue;
                DropSession();
                ProfileChanged?.Invoke();
                throw new ApiException(HttpStatusCode.Unauthorized, "Přihlášení vypršelo, přihlaste se znovu.");
            }
            if (resp.StatusCode == HttpStatusCode.Unauthorized)
            {
                throw new ApiException(HttpStatusCode.Unauthorized, "Server odmítl přihlášení.");
            }
            if (resp.StatusCode == HttpStatusCode.Forbidden)
            {
                throw new ApiException(HttpStatusCode.Forbidden, "Účet nemá oprávnění k tomuto spolku.");
            }
            if (!resp.IsSuccessStatusCode)
            {
                throw new ApiException(resp.StatusCode, $"Server odpověděl chybou ({(int)resp.StatusCode}).");
            }

            return await resp.Content.ReadFromJsonAsync<T>(Json, ct)
                ?? throw new ApiException(resp.StatusCode, "Server vrátil prázdnou odpověď.");
        }
    }

    /// <summary>True, pokud je k dispozici nový přístupový token. Chyba sítě se šíří výjimkou, aby se uživatel kvůli výpadku neodhlásil.</summary>
    private async Task<bool> RefreshTokenAsync(string? staleToken, CancellationToken ct)
    {
        await _refreshGate.WaitAsync(ct);
        try
        {
            if (_access != staleToken) return _access is not null;
            if (_refresh is null || ServerUrl is not { } server) return false;

            using var resp = await _http.PostAsJsonAsync(new Uri(new Uri(server), "api/auth/refresh"),
                new { refreshToken = _refresh }, Json, ct);
            if (resp.StatusCode == HttpStatusCode.Unauthorized) return false;
            if (!resp.IsSuccessStatusCode) throw new ApiException(resp.StatusCode, $"Server odpověděl chybou ({(int)resp.StatusCode}).");

            var tokens = await resp.Content.ReadFromJsonAsync<TokenResponse>(Json, ct);
            if (tokens?.AccessToken is null || tokens.RefreshToken is null) return false;
            _access = tokens.AccessToken;
            _refresh = tokens.RefreshToken;
            await PersistAsync();
            return true;
        }
        finally
        {
            _refreshGate.Release();
        }
    }

    private async Task PersistAsync()
    {
        try
        {
            if (_access is not null) await SecureStorage.Default.SetAsync(AccessKey, _access);
            if (_refresh is not null) await SecureStorage.Default.SetAsync(RefreshKey, _refresh);
            if (_profile is not null) await SecureStorage.Default.SetAsync(ProfileKey, JsonSerializer.Serialize(_profile, Json));
        }
        catch (Exception)
        {
            // Bez úložiště zůstane přihlášení jen do ukončení aplikace.
        }
    }

    private void DropSession()
    {
        _access = _refresh = null;
        _profile = null;
        ClearStorage();
    }

    private static void ClearStorage()
    {
        try
        {
            SecureStorage.Default.Remove(AccessKey);
            SecureStorage.Default.Remove(RefreshKey);
            SecureStorage.Default.Remove(ProfileKey);
        }
        catch (Exception)
        {
        }
    }

    private sealed class TokenResponse
    {
        public string? AccessToken { get; set; }
        public string? RefreshToken { get; set; }
    }
}
