using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using OrdoHuberti.Control.Contracts;

namespace OrdoHuberti.ControlApp;

public sealed class ApiException(string message) : Exception(message);

/// <summary>Klient API Controlu (/api/v1). Chyby převádí na ApiException se srozumitelným textem.</summary>
public sealed class ApiClient : IDisposable
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    readonly HttpClient http;

    public ApiClient(string baseUrl, string apiKey)
    {
        var root = string.IsNullOrWhiteSpace(baseUrl) ? "http://localhost" : baseUrl.Trim().TrimEnd('/');
        http = new HttpClient { BaseAddress = new Uri(root + "/api/v1/"), Timeout = TimeSpan.FromMinutes(5) };
        if (!string.IsNullOrWhiteSpace(apiKey))
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", apiKey.Trim());
    }

    public Task<ApiResultDto?> StatusAsync() => GetAsync<ApiResultDto>("status");
    public async Task<List<InstanceSummaryDto>> InstancesAsync() => await GetAsync<List<InstanceSummaryDto>>("instances") ?? [];
    public Task<InstanceDetailDto?> InstanceAsync(Guid id) => GetAsync<InstanceDetailDto>($"instances/{id}");
    public async Task<List<CatalogItemDto>> CatalogAsync(string q) => await GetAsync<List<CatalogItemDto>>("catalog?q=" + Uri.EscapeDataString(q)) ?? [];
    public async Task<CatalogListDto> HonitbyAsync(string filter, string q) =>
        await GetAsync<CatalogListDto>($"honitby?filter={Uri.EscapeDataString(filter)}&q={Uri.EscapeDataString(q)}") ?? new CatalogListDto(0, 0, 0, 0, []);
    public async Task<List<AuditDto>> AuditAsync(int take = 200) => await GetAsync<List<AuditDto>>("audit?take=" + take) ?? [];
    public async Task<List<DemoDto>> DemosAsync() => await GetAsync<List<DemoDto>>("demos") ?? [];
    public Task<ApiResultDto?> ExtendDemoAsync(Guid id, int days) => SendAsync(HttpMethod.Post, $"demos/{id}/extend?days={days}", null);
    public Task<ApiResultDto?> DeleteDemoAsync(Guid id) => SendAsync(HttpMethod.Delete, $"demos/{id}", null);
    public Task<ApiResultDto?> ConvertDemoAsync(Guid id) => SendAsync(HttpMethod.Post, $"demos/{id}/convert", null);

    public Task<ApiResultDto?> ProvisionAsync(Guid id) => SendAsync(HttpMethod.Post, $"instances/{id}/provision", null);
    public Task<ApiResultDto?> UpdateLicenseAsync(Guid id, LicenseUpdateDto dto) => SendAsync(HttpMethod.Put, $"instances/{id}/license", dto);
    public Task<ApiResultDto?> ExtendLicenseAsync(Guid id) => SendAsync(HttpMethod.Post, $"instances/{id}/license/extend", null);
    public Task<ApiResultDto?> ChangeStatusAsync(Guid id, string status) => SendAsync(HttpMethod.Post, $"instances/{id}/status", new StatusChangeDto(status));
    public Task<ApiResultDto?> CreateOrderAsync(NewOrderDto dto) => SendAsync(HttpMethod.Post, "orders", dto);
    public Task<ApiResultDto?> BackupAsync() => SendAsync(HttpMethod.Post, "backup", null);
    public Task<ApiResultDto?> CopyHonitbaAsync(CopyHonitbaDto dto) => SendAsync(HttpMethod.Post, "honitba/copy", dto);

    async Task<T?> GetAsync<T>(string url)
    {
        using var response = await SendRawAsync(() => http.GetAsync(url));
        return await response.Content.ReadFromJsonAsync<T>(Json);
    }

    async Task<ApiResultDto?> SendAsync(HttpMethod method, string url, object? body)
    {
        using var response = await SendRawAsync(() => http.SendAsync(new HttpRequestMessage(method, url)
        {
            Content = body is null ? null : JsonContent.Create(body, body.GetType(), options: Json),
        }));
        return await response.Content.ReadFromJsonAsync<ApiResultDto>(Json);
    }

    static async Task<HttpResponseMessage> SendRawAsync(Func<Task<HttpResponseMessage>> send)
    {
        HttpResponseMessage response;
        try { response = await send(); }
        catch (TaskCanceledException) { throw new ApiException("Control neodpovídá (vypršel časový limit)."); }
        catch (HttpRequestException ex) { throw new ApiException("Control není dostupný: " + ex.Message); }

        if (response.IsSuccessStatusCode) return response;
        using (response)
        {
            if (response.StatusCode == HttpStatusCode.Unauthorized)
                throw new ApiException("Neplatný klíč API. Zkontrolujte nastavení připojení.");
            string? error = null;
            try { error = (await response.Content.ReadFromJsonAsync<ApiErrorDto>(Json))?.Error; } catch { }
            throw new ApiException(error ?? $"Chyba {(int)response.StatusCode} {response.ReasonPhrase}");
        }
    }

    public void Dispose() => http.Dispose();
}
