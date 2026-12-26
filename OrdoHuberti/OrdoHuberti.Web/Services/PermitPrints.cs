using System.Globalization;
using System.Net;
using System.Text;
using OrdoHuberti.Shared.Models;
using OrdoHuberti.Shared.Services;

namespace OrdoHuberti.Web.Services;

/// <summary>Tisk povolenky hosta v kartovém formátu (85,6 × 54 mm) a s podmínkami na druhé straně. Jde o podklad, který hospodář před vydáním zkontroluje a podepíše.</summary>
public static class PermitPrints
{
    public static void MapPermitPrints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/tisk/povolenka/{id:guid}", async (Guid id, HttpContext ctx, ITenantContext tenant,
            ICrudService<GuestPermit> permits, IMemberService members, IGroundService grounds) =>
        {
            if (ctx.User.GetTenantId() != tenant.Current.Id) return Results.Forbid();

            var permit = (await permits.GetAllAsync()).FirstOrDefault(p => p.Id == id);
            if (permit is null) return Results.NotFound();

            var issuer = permit.IssuedByMemberId is { } mid ? (await members.GetAllAsync()).FirstOrDefault(m => m.Id == mid) : null;
            return Results.Content(Render(permit, issuer, await grounds.GetGroundAsync()), "text/html; charset=utf-8");
        }).RequireAuthorization(Policies.Manage);
    }

    private static string Render(GuestPermit p, Member? issuer, HuntingGround? ground)
    {
        var cz = CultureInfo.GetCultureInfo("cs-CZ");
        var holder = ground?.UserName ?? ground?.HolderName;
        var groundName = ground is null ? "" : string.Join(", ", new[] { ground.Name, ground.Code is { Length: > 0 } c ? "kód " + c : null }.Where(s => !string.IsNullOrEmpty(s)));
        var validity = p.ValidFrom == p.ValidTo ? p.ValidFrom.ToString("d. M. yyyy", cz) : $"{p.ValidFrom.ToString("d. M. yyyy", cz)} – {p.ValidTo.ToString("d. M. yyyy", cz)}";

        var sb = new StringBuilder();
        sb.Append("<!DOCTYPE html><html lang=\"cs\"><head><meta charset=\"utf-8\"><title>Povolenka k lovu</title><style>")
          .Append("body{font-family:Georgia,serif;color:#183d2e;margin:24px;background:#fff}")
          .Append(".card{width:85.6mm;height:54mm;box-sizing:border-box;border:1.5px solid #183d2e;border-radius:3mm;padding:3mm 4mm;margin:0 0 10px;font-size:8.5pt;line-height:1.25;overflow:hidden;position:relative}")
          .Append(".card h1{font-size:11pt;margin:0 0 1mm;border-bottom:1px solid #d9ad52;padding-bottom:1mm}")
          .Append(".card dl{margin:0;display:grid;grid-template-columns:20mm 1fr;gap:.6mm 2mm}.card dt{color:#555}.card dd{margin:0;font-weight:bold}")
          .Append(".card .sign{position:absolute;right:4mm;bottom:2.5mm;border-top:1px solid #183d2e;width:34mm;text-align:center;font-size:7pt;padding-top:.5mm}")
          .Append(".cond{width:85.6mm;box-sizing:border-box;border:1px dashed #999;padding:3mm 4mm;font-size:7.5pt;line-height:1.3}.cond h2{font-size:9pt;margin:0 0 1mm}.cond ol{margin:0;padding-left:4mm}")
          .Append(".bar{margin-bottom:14px}.note{font-size:.7rem;color:#666;margin-top:10px;max-width:90mm}button{font:inherit;padding:6px 14px;cursor:pointer}")
          .Append("@media print{.bar,.note{display:none}body{margin:8mm}}")
          .Append("</style></head><body><div class=\"bar\"><button onclick=\"window.print()\">Tisk</button></div>")
          .Append("<div class=\"card\"><h1>Povolenka k lovu</h1><dl>");

        void Row(string label, string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            sb.Append("<dt>").Append(E(label)).Append("</dt><dd>").Append(E(value)).Append("</dd>");
        }

        Row("Honitba", groundName);
        Row("Host", p.GuestName);
        Row("Kontakt", p.GuestContact);
        Row("Platnost", validity);
        Row("Rozsah", p.Scope);
        Row("Poplatek", p.Fee > 0 ? p.Fee.ToString("N0", cz) + " Kč" + (p.Paid ? " (zaplaceno)" : " (nezaplaceno)") : null);
        Row("Vydal", issuer?.DisplayName ?? holder);
        sb.Append("</dl><div class=\"sign\">podpis a razítko</div></div>");

        sb.Append("<div class=\"cond\"><h2>Podmínky</h2><ol>")
          .Append("<li>Povolenka platí jen v uvedené době, v rozsahu a v honitbě uvedené na líci.</li>")
          .Append("<li>Host je povinen mít u sebe platný lovecký lístek a zbrojní průkaz a předložit je na požádání.</li>")
          .Append("<li>Host dodržuje zákon o myslivosti, doby lovu a pokyny myslivecké stráže a hospodáře.</li>")
          .Append("<li>Každý ulovený kus se označí plombou a zapíše do lovecké evidence ještě v den lovu.</li>");
        if (!string.IsNullOrWhiteSpace(p.Note)) sb.Append("<li>").Append(E(p.Note)).Append("</li>");
        sb.Append("</ol></div>")
          .Append("<p class=\"note\">Pracovní podklad z aplikace OrdoHuberti. Podmínky upravte podle řádu své honitby a údaje před vydáním ověřte.</p></body></html>");
        return sb.ToString();
    }

    private static string E(string? s) => WebUtility.HtmlEncode(s ?? "");
}
