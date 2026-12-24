using System.Globalization;
using System.Text;
using OrdoHuberti.Shared.Models;
using OrdoHuberti.Shared.Services;

namespace OrdoHuberti.Web.Services;

/// <summary>Exporty do CSV pro Excel: středník, desetinná čárka, UTF-8 s BOM.</summary>
public static class CsvExport
{
    public static void MapCsvExport(this IEndpointRouteBuilder app)
    {
        app.MapGet("/export/clenove.csv", async (HttpContext ctx, ITenantContext tenant, IMemberService members) =>
        {
            if (ctx.User.GetTenantId() != tenant.Current.Id) return Results.Forbid();

            var rows = new List<string[]> { new[] { "Jméno", "E-mail", "Telefon", "Role", "Zbrojní průkaz č.", "Zbrojní průkaz do", "Lovecký lístek č.", "Lovecký lístek do", "Příspěvek zaplacen", "Brigády (h)" } };
            foreach (var m in await members.GetAllAsync())
                rows.Add(new[] { Text(m.DisplayName), Text(m.Email), Text(m.Phone), Text(m.Role.Cz()), Text(m.FirearmLicenseNumber), Date(m.FirearmLicenseValidTo), Text(m.HuntingTicketNumber), Date(m.HuntingTicketValidTo), Policies.PaysFee(m.Role) ? (m.FeePaid ? "ano" : "ne") : "neplatí", Number(m.BrigadeHours) });

            return File(rows, $"clenove-{DateTime.Today:yyyyMMdd}.csv");
        }).RequireAuthorization(Policies.Staff);

        app.MapGet("/export/ulovky.csv", async (int? rok, HttpContext ctx, ITenantContext tenant, IHarvestService harvest, IMemberService members, IGameCatalogService catalog) =>
        {
            var user = ctx.User;
            if (user.GetTenantId() != tenant.Current.Id || user.GetRole() is not { } role) return Results.Forbid();

            var year = rok is >= 1990 and <= 2100 ? rok.Value : DateTime.Today.Year;
            var manage = Policies.IsManage(role);
            var myId = user.GetMemberId();
            var names = (await members.GetAllAsync()).ToDictionary(m => m.Id, m => m.DisplayName);
            var game = await catalog.GetAsync();

            var rows = new List<string[]> { new[] { "Datum", "Druh", "Kategorie", "Lovec", "Váha (kg)", "Místo", "Šířka", "Délka", "Poznámka", "Plomba", "Body CIC", "Medaile", "Cena za kg", "Vet. protokol", "Prohlížitel", "Věková třída", "Původ" } };
            foreach (var r in (await harvest.GetRecordsAsync(year)).OrderBy(r => r.Date))
            {
                // Člen bez práv správy dostane jen své úlovky.
                if (!manage && (myId is null || r.MemberId != myId)) continue;
                rows.Add(new[]
                {
                    r.Date.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture), Text(game.Species(r.GameId)), Text(game.Category(r.GameId)),
                    Text(r.MemberId is { } id && names.TryGetValue(id, out var n) ? n : null),
                    r.WeightKg is { } w ? Number(w) : "", Text(r.Place),
                    r.Latitude is { } la ? Number((decimal)la, 6) : "", r.Longitude is { } lo ? Number((decimal)lo, 6) : "",
                    Text(r.Note),
                    Text(r.TagNumber), r.CicPoints is { } cp ? Number(cp) : "", Text(r.Medal?.Cz()),
                    r.PricePerKg is { } pk ? Number(pk) : "", Text(r.VetProtocolNumber), Text(r.Inspector),
                    r.AgeClass is { } ac ? ac.ToString(CultureInfo.InvariantCulture) : "", Text(r.Origin?.Cz()),
                });
            }


            return File(rows, $"ulovky-{year}.csv");
        }).RequireAuthorization(Policies.FullMember);

        app.MapGet("/export/plomby-vyuzite.csv", async (int? rok, HttpContext ctx, ITenantContext tenant, IHarvestService harvest, IMemberService members, IGameCatalogService catalog) =>
        {
            if (ctx.User.GetTenantId() != tenant.Current.Id) return Results.Forbid();

            var year = rok is >= 1990 and <= 2100 ? rok.Value : 0;
            var names = (await members.GetAllAsync()).ToDictionary(m => m.Id, m => m.DisplayName);
            var game = await catalog.GetAsync();

            var rows = new List<string[]> { new[] { "Plomba", "Datum", "Druh", "Kategorie", "Lovec", "Váha (kg)", "Místo" } };
            foreach (var r in (await harvest.GetTaggedRecordsAsync()).Where(r => year == 0 || r.Date.Year == year).OrderBy(r => r.TagNumber, StringComparer.CurrentCultureIgnoreCase))
            {
                rows.Add(new[]
                {
                    Text(r.TagNumber), r.Date.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture), Text(game.Species(r.GameId)), Text(game.Category(r.GameId)),
                    Text(r.MemberId is { } id && names.TryGetValue(id, out var n) ? n : null),
                    r.WeightKg is { } w ? Number(w) : "", Text(r.Place),
                });
            }

            return File(rows, year == 0 ? "plomby-vyuzite.csv" : $"plomby-vyuzite-{year}.csv");
        }).RequireAuthorization(Policies.FullMember);
    }

    private static IResult File(List<string[]> rows, string fileName)
    {
        var sb = new StringBuilder();
        foreach (var row in rows) sb.Append(string.Join(';', row.Select(Quote))).Append("\r\n");
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
        return Results.File(bytes, "text/csv; charset=utf-8", fileName);
    }

    // Buňka začínající znakem vzorce by se v Excelu spustila; předřazená apostrofa ji změní na text.
    private static string Text(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        return value[0] is '=' or '+' or '-' or '@' or '\t' or '\r' ? "'" + value : value;
    }

    private static string Date(DateOnly? d) => d?.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) ?? "";

    private static string Number(decimal value, int decimals = 2) =>
        value.ToString("0." + new string('#', decimals), CultureInfo.InvariantCulture).Replace('.', ',');

    private static string Quote(string cell) =>
        cell.IndexOfAny([';', '"', '\r', '\n']) >= 0 ? "\"" + cell.Replace("\"", "\"\"") + "\"" : cell;
}
