using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.Data;
using Microsoft.Extensions.Options;
using OrdoHuberti.Data;
using OrdoHuberti.Shared.Models;
using OrdoHuberti.Shared.Services;
using SharedLoginRequest = OrdoHuberti.Shared.Models.LoginRequest;

namespace OrdoHuberti.Web.Services;

public static class ApiEndpoints
{
    // Mobilní API přijímá jen token (ne cookie), takže ho nelze zneužít z cizí webové stránky.
    private static readonly AuthorizeAttribute BearerOnly = new() { AuthenticationSchemes = IdentityConstants.BearerScheme };

    public static void MapOrdoApi(this IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/api/auth");

        // Přihlášení vydá přístupový a obnovovací token. Registrace úplně chybí: účty zakládá jen správce.
        auth.MapPost("/login", async (SharedLoginRequest login, SignInManager<AppUser> signIn) =>
        {
            signIn.AuthenticationScheme = IdentityConstants.BearerScheme;
            var result = await signIn.PasswordSignInAsync(login.Email, login.Password, isPersistent: false, lockoutOnFailure: true);
            if (result.IsLockedOut) return Results.Problem("Účet je dočasně zamčen kvůli opakovaným chybným pokusům.", statusCode: 429);
            if (!result.Succeeded) return Results.Problem("Nesprávný e-mail nebo heslo.", statusCode: 401);
            return Results.Empty;
        }).AllowAnonymous();

        auth.MapPost("/refresh", async (RefreshRequest request, SignInManager<AppUser> signIn,
            IOptionsMonitor<BearerTokenOptions> options, TimeProvider time) =>
        {
            var ticket = options.Get(IdentityConstants.BearerScheme).RefreshTokenProtector.Unprotect(request.RefreshToken);
            if (ticket?.Properties.ExpiresUtc is not { } expires || time.GetUtcNow() >= expires
                || await signIn.ValidateSecurityStampAsync(ticket.Principal) is not { } user)
                return Results.Challenge(authenticationSchemes: new[] { IdentityConstants.BearerScheme });

            var principal = await signIn.CreateUserPrincipalAsync(user);
            return Results.SignIn(principal, authenticationScheme: IdentityConstants.BearerScheme);
        }).AllowAnonymous();

        app.MapGet("/api/me", (HttpContext ctx, ITenantContext tenant) =>
        {
            var user = ctx.User;
            if (user.GetRole() is not { } role || user.GetTenantId() != tenant.Current.Id) return Results.Forbid();
            return Results.Ok(new UserProfile
            {
                Email = user.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value ?? "",
                MemberId = user.GetMemberId(),
                FullName = user.Identity?.Name ?? "",
                Role = role,
                TenantId = tenant.Current.Id,
                TenantName = tenant.Current.Name,
            });
        }).RequireAuthorization(BearerOnly);

        app.MapPost("/api/sync", async (SyncRequest request, HttpContext ctx, ITenantContext tenant, SyncServer server) =>
        {
            var user = ctx.User;
            if (user.GetRole() is not { } role || user.GetMemberId() is not { } memberId || user.GetTenantId() != tenant.Current.Id)
                return Results.Forbid();
            return Results.Ok(await server.SyncAsync(request, new SyncCaller(role, memberId)));
        }).RequireAuthorization(BearerOnly);

        // V demu sdílí všechny ukázkové honitby jednu databázi, takže se celá záloha nestahuje.
        app.MapGet("/api/admin/backup/download", async (BackupStore backups, DemoOptions demo) =>
            demo.Enabled
                ? Results.NotFound()
                : Results.File(await backups.CreateZipAsync(), "application/zip", $"ordohuberti-{DateTime.UtcNow:yyyyMMdd-HHmmss}.zip"))
            .RequireAuthorization(Policies.Admin);

        // Odhlášení z webu; formulář nese antiforgery token, aby cizí stránka uživatele neodhlásila.
        app.MapPost("/account/logout", async (HttpContext ctx, IAntiforgery antiforgery, SignInManager<AppUser> signIn) =>
        {
            try
            {
                await antiforgery.ValidateRequestAsync(ctx);
            }
            catch (AntiforgeryValidationException)
            {
                return Results.BadRequest();
            }

            await signIn.SignOutAsync();
            return Results.LocalRedirect("~/login");
        });
    }
}
