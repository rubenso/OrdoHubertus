using Microsoft.AspNetCore.Antiforgery;
using OrdoHuberti.Shared.Models;

namespace OrdoHuberti.Web.Services;

/// <summary>
/// Zobrazení aplikace očima jiné role. Smí jen skutečný administrátor; volba se ukládá do cookie
/// a při každém požadavku ji znovu ověří <see cref="MemberClaimsTransformation"/>.
/// </summary>
public static class ViewAsSwitch
{
    public const string CookieName = "oh_viewas";

    public static void MapViewAsSwitch(this IEndpointRouteBuilder app)
    {
        app.MapPost("/role/zobrazit", async (HttpContext ctx, IAntiforgery antiforgery) =>
        {
            try
            {
                await antiforgery.ValidateRequestAsync(ctx);
            }
            catch (AntiforgeryValidationException)
            {
                return Results.BadRequest();
            }

            var user = ctx.User;
            if (user.Identity?.IsAuthenticated != true || !user.CanViewAs()) return Results.Forbid();

            var form = await ctx.Request.ReadFormAsync();
            var value = form["role"].ToString();
            if (Enum.TryParse<MemberRole>(value, out var role) && Enum.IsDefined(role))
            {
                ctx.Response.Cookies.Append(CookieName, role.ToString(), new CookieOptions
                {
                    HttpOnly = true,
                    Secure = ctx.Request.IsHttps,
                    SameSite = SameSiteMode.Lax,
                    Expires = DateTimeOffset.UtcNow.AddDays(1),
                    IsEssential = true,
                });
            }
            else
            {
                ctx.Response.Cookies.Delete(CookieName);
            }

            return Results.LocalRedirect("~/");
        });
    }
}
