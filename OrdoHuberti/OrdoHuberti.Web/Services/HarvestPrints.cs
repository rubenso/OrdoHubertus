using System.Globalization;
using System.Net;
using System.Text;
using OrdoHuberti.Shared.Models;
using OrdoHuberti.Shared.Services;

namespace OrdoHuberti.Web.Services;

/// <summary>
/// Tisk z úlovku: lístek o původu zvěře, štítek k trofeji a žádanka o veterinární vyšetření.
/// Jde o pracovní podklady z dat aplikace; nenahrazují úřední vzory a podepisuje je uživatel honitby.
/// </summary>
public static class HarvestPrints
{
    private static readonly string[] Kinds = ["puvod", "stitek", "vet"];

    public static void MapHarvestPrints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/tisk/ulovek/{id:guid}/{kind}", async (Guid id, string kind, int? rok, HttpContext ctx, ITenantContext tenant,
            IHarvestService harvest, IMemberService members, IGameCatalogService catalog, IGroundService grounds) =>
        {
            var user = ctx.User;
            if (user.GetTenantId() != tenant.Current.Id || user.GetRole() is not { } role) return Results.Forbid();
            if (!Kinds.Contains(kind)) return Results.NotFound();

            var year = rok is >= 1990 and <= 2100 ? rok.Value : DateTime.Today.Year;
            HarvestRecord? record = null;
            foreach (var y in new[] { year, year - 1, year + 1 })
            {
                record = (await harvest.GetRecordsAsync(y)).FirstOrDefault(r => r.Id == id);
                if (record is not null) break;
            }
            if (record is null) return Results.NotFound();

            // Člen bez práv správy vytiskne jen svůj úlovek.
            if (!Policies.IsManage(role) && (user.GetMemberId() is not { } me || record.MemberId != me)) return Results.Forbid();

            var hunter = record.MemberId is { } mid ? (await members.GetAllAsync()).FirstOrDefault(m => m.Id == mid) : null;
            var game = await catalog.GetAsync();
            var ground = await grounds.GetGroundAsync();
            return Results.Content(Render(kind, record, hunter, game, ground), "text/html; charset=utf-8");
        }).RequireAuthorization(Policies.FullMember);
    }

    private static string Render(string kind, HarvestRecord r, Member? hunter, GameLookup game, HuntingGround? ground)
    {
        var species = game.Species(r.GameId);
        var category = game.Category(r.GameId);
        var kindName = game.Name(r.GameId);
        var groundName = ground is null ? "" : string.Join(", ", new[] { ground.Name, ground.Code is { Length: > 0 } c ? "kód " + c : null }.Where(s => !string.IsNullOrEmpty(s)));
        var date = r.Date.ToString("d. M. yyyy", CultureInfo.GetCultureInfo("cs-CZ"));
        var weight = r.WeightKg is { } w ? w.ToString("0.##", CultureInfo.GetCultureInfo("cs-CZ")) + " kg" : "";
        var cic = r.CicPoints is { } cp ? cp.ToString("0.##", CultureInfo.GetCultureInfo("cs-CZ")) : "";

        var title = kind switch
        {
            "puvod" => "Lístek o původu zvěře",
            "stitek" => "Štítek k trofeji",
            _ => "Žádanka o veterinární vyšetření"
        };

        var sb = new StringBuilder();
        sb.Append("<!DOCTYPE html><html lang=\"cs\"><head><meta charset=\"utf-8\"><title>").Append(E(title)).Append("</title>")
          .Append("<style>")
          .Append("body{font-family:Georgia,serif;color:#183d2e;margin:24px auto;max-width:").Append(kind == "stitek" ? "420px" : "720px").Append(";padding:0 12px}")
          .Append(".sheet{border:2px solid #183d2e;padding:18px 22px}h1{font-size:1.4rem;margin:0 0 4px}h2{font-size:.8rem;text-transform:uppercase;letter-spacing:.08em;margin:18px 0 6px;color:#2f6b4f}")
          .Append("table{width:100%;border-collapse:collapse}td,th{border-bottom:1px solid #ccc;padding:6px 4px;text-align:left;vertical-align:top}th{width:38%;font-weight:normal;color:#555}")
          .Append(".sign{display:flex;gap:40px;margin-top:46px}.sign div{flex:1;border-top:1px solid #183d2e;padding-top:4px;font-size:.85rem}")
          .Append(".note{font-size:.75rem;color:#666;margin-top:14px}.big{font-size:1.6rem;font-weight:bold}.bar{margin:14px 0}button{font:inherit;padding:6px 14px;cursor:pointer}")
          .Append("@media print{.bar{display:none}body{margin:0}}")
          .Append("</style></head><body>")
          .Append("<div class=\"bar\"><button onclick=\"window.print()\">Tisk</button></div><div class=\"sheet\">")
          .Append("<h1>").Append(E(title)).Append("</h1>");
        if (groundName.Length > 0) sb.Append("<div>Honitba: ").Append(E(groundName)).Append("</div>");

        void Row(string label, string? value, bool force = false)
        {
            if (!force && string.IsNullOrWhiteSpace(value)) return;
            sb.Append("<tr><th>").Append(E(label)).Append("</th><td>").Append(string.IsNullOrWhiteSpace(value) ? "&nbsp;" : E(value)).Append("</td></tr>");
        }

        if (kind == "stitek")
        {
            sb.Append("<p class=\"big\">").Append(E(species)).Append("</p>");
            if (category.Length > 0) sb.Append("<div>").Append(E(category)).Append("</div>");
            sb.Append("<table>");
            Row("Ulovil", hunter?.DisplayName, true);
            Row("Datum", date);
            Row("Místo", r.Place);
            Row("Plomba", r.TagNumber);
            Row("Váha", weight);
            Row("Body CIC", cic);
            Row("Medaile", r.Medal?.Cz());
            sb.Append("</table>");
        }
        else
        {
            sb.Append("<h2>Zvěř</h2><table>");
            Row("Druh", species, true);
            Row("Kategorie", category);
            if (kindName != species && category.Length == 0) Row("Označení", kindName);
            Row("Číslo plomby", r.TagNumber, true);
            Row("Hmotnost", weight);
            if (kind == "puvod" && r.Origin is { } origin) Row("Původ", origin.Cz());
            sb.Append("</table><h2>Lov</h2><table>");
            Row("Datum lovu", date, true);
            Row("Místo lovu", r.Place, true);
            if (r.Latitude is { } la && r.Longitude is { } lo)
                Row("GPS", la.ToString("0.00000", CultureInfo.InvariantCulture) + ", " + lo.ToString("0.00000", CultureInfo.InvariantCulture));
            Row("Lovec", hunter?.DisplayName, true);
            if (kind == "puvod")
            {
                Row("Číslo loveckého lístku", hunter?.HuntingTicketNumber);
                Row("Prohlížitel zvěřiny", r.Inspector, true);
                Row("Číslo veterinárního protokolu", r.VetProtocolNumber);
            }
            else
            {
                Row("Prohlížitel zvěřiny", r.Inspector);
                Row("Žadatel (uživatel honitby)", ground?.UserName ?? ground?.HolderName, true);
                Row("Adresa žadatele", ground?.UserAddress ?? ground?.HolderAddress);
                Row("Kontakt", ground?.UserContact ?? ground?.HolderContact);
                Row("Požadované vyšetření", species.Contains("prase", StringComparison.CurrentCultureIgnoreCase) ? "☐ trichinelóza   ☐ jiné: ____________" : "☐ ____________________", true);
                Row("Poznámka", r.Note);
            }
            sb.Append("</table>");
            sb.Append("<div class=\"sign\"><div>").Append(kind == "puvod" ? "Podpis lovce / prohlížitele" : "Podpis žadatele").Append("</div><div>Razítko a datum</div></div>");
        }

        sb.Append("<p class=\"note\">Pracovní podklad vytvořený z dat aplikace OrdoHuberti. Před použitím ověřte údaje a soulad s platným vzorem.</p></div></body></html>");
        return sb.ToString();
    }

    private static string E(string? s) => WebUtility.HtmlEncode(s ?? "");
}
