using System.Net;
using System.Net.Http.Headers;
using OrdoHuberti.Control.Contracts;

namespace OrdoHuberti.Control.Services;

/// <summary>Správa dem z Controlu. Demo běží v Azure jako samostatná aplikace; Control se k němu hlásí klíčem (Demo:AdminKey) na adrese Demo:Url.</summary>
public sealed class DemoAdminService(IHttpClientFactory httpFactory, IConfiguration config)
{
    public bool IsConfigured => !string.IsNullOrWhiteSpace(config["Demo:Url"]) && !string.IsNullOrWhiteSpace(config["Demo:AdminKey"]);

    public async Task<List<DemoDto>> ListAsync()
    {
        using var response = await SendAsync(HttpMethod.Get, "signups");
        return await response.Content.ReadFromJsonAsync<List<DemoDto>>(new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)) ?? [];
    }

    public async Task<DateTime?> ExtendAsync(Guid id, int days)
    {
        using var response = await SendAsync(HttpMethod.Post, $"signups/{id}/extend?days={days}");
        var body = await response.Content.ReadFromJsonAsync<ExtendResult>(new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        return body?.ExpiresAt;
    }

    public async Task DeleteAsync(Guid id)
    {
        using var response = await SendAsync(HttpMethod.Delete, $"signups/{id}");
    }

    /// <summary>Stáhne samostatnou databázi honitby dema (včetně dat) do souboru.</summary>
    public async Task DownloadExportAsync(Guid id, string destination)
    {
        using var response = await SendAsync(HttpMethod.Get, $"signups/{id}/export");
        await using var file = File.Create(destination);
        await response.Content.CopyToAsync(file);
    }

    private sealed record ExtendResult(DateTime ExpiresAt);

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path)
    {
        if (!IsConfigured) throw new InvalidOperationException("Správa dem není nastavená (Demo:Url a Demo:AdminKey v konfiguraci Controlu).");
        var root = config["Demo:Url"]!.Trim().TrimEnd('/');
        using var request = new HttpRequestMessage(method, $"{root}/api/demo-admin/{path}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", config["Demo:AdminKey"]!.Trim());

        HttpResponseMessage response;
        try { response = await httpFactory.CreateClient("catalog").SendAsync(request); }
        catch (HttpRequestException ex) { throw new InvalidOperationException("Demo není dostupné: " + ex.Message); }
        catch (TaskCanceledException) { throw new InvalidOperationException("Demo neodpovídá (vypršel časový limit)."); }

        if (response.IsSuccessStatusCode) return response;
        var status = response.StatusCode;
        response.Dispose();
        throw new InvalidOperationException(status switch
        {
            HttpStatusCode.Unauthorized => "Demo odmítlo klíč (Demo:AdminKey se liší).",
            HttpStatusCode.NotFound => "Demo nenalezeno, nebo na demu není správa zapnutá (Demo__AdminKey).",
            _ => $"Demo vrátilo chybu {(int)status}.",
        });
    }
}
