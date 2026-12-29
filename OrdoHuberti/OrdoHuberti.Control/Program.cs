using System.Net;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using OrdoHuberti.Control.Api;
using OrdoHuberti.Control.Components;
using OrdoHuberti.Control.Data;
using OrdoHuberti.Control.Services;

var builder = WebApplication.CreateBuilder(args);

var dataDirectory = builder.Configuration["DataDirectory"] is { Length: > 0 } configured
    ? Path.GetFullPath(configured, builder.Environment.ContentRootPath)
    : Path.Combine(builder.Environment.ContentRootPath, "App_Data");
Directory.CreateDirectory(dataDirectory);
var paths = new ControlPaths(dataDirectory);
builder.Services.AddSingleton(paths);

builder.Services.AddDbContextFactory<ControlDbContext>(o => o.UseSqlite($"Data Source={paths.ControlDatabase};Default Timeout=30"));
builder.Services.AddScoped<ProvisioningService>();
builder.Services.AddScoped<BusinessService>();
builder.Services.AddSingleton<BackupService>();
builder.Services.AddHostedService<BackupScheduler>();
builder.Services.AddSingleton(ApiKey.Resolve(builder.Configuration, dataDirectory));
builder.Services.AddHttpClient("catalog", c => { c.Timeout = TimeSpan.FromSeconds(150); c.DefaultRequestHeaders.UserAgent.ParseAdd("OrdoHuberti-Control/1.0"); });
builder.Services.AddSingleton<CatalogImportService>();
builder.Services.AddSingleton<CatalogAdminService>();
builder.Services.AddSingleton<CatalogJobService>();
builder.Services.AddSingleton<DemoAdminService>();
builder.Services.AddScoped<DemoConversionService>();
builder.Services.AddRazorComponents().AddInteractiveServerComponents();

// Provozovatel je jediný uživatel; heslo je v konfiguraci (Control:OperatorPassword), nikdy v kódu.
var operatorPassword = builder.Configuration["Control:OperatorPassword"];
if (string.IsNullOrEmpty(operatorPassword))
{
    if (!builder.Environment.IsDevelopment()) throw new InvalidOperationException("Chybí konfigurace Control:OperatorPassword.");
    operatorPassword = Convert.ToHexString(RandomNumberGenerator.GetBytes(8));
    Console.WriteLine($"Vývojové heslo provozovatele (jen pro tento běh): {operatorPassword}");
}

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.LoginPath = "/login";
        o.Cookie.Name = "oh_control";
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Strict;
        o.ExpireTimeSpan = TimeSpan.FromHours(8);
    })
    .AddScheme<AuthenticationSchemeOptions, ApiKeyHandler>(ApiKey.Scheme, _ => { });
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
    .AddPolicy(ApiKey.Policy, p => p.AddAuthenticationSchemes(ApiKey.Scheme).RequireAuthenticatedUser());
builder.Services.AddCascadingAuthenticationState();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    await using var db = await scope.ServiceProvider.GetRequiredService<IDbContextFactory<ControlDbContext>>().CreateDbContextAsync();
    await db.Database.EnsureCreatedAsync();
    // Do doby zavedení migrací se do stávající databáze doplní nové tabulky a sloupce (po záloze souboru).
    await CatalogSchema.UpgradeAsync(db, paths.ControlDatabase);
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();
app.MapStaticAssets();

static string LoginHtml(string? error) => $$"""
    <!DOCTYPE html><html lang="cs"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
    <title>OrdoHuberti Control – přihlášení</title><link rel="stylesheet" href="/app.css"></head>
    <body><main class="login"><h1>OrdoHuberti Control</h1>{{(error is null ? "" : $"<p class=\"err\">{WebUtility.HtmlEncode(error)}</p>")}}
    <form method="post" action="/login"><label>Heslo provozovatele<input type="password" name="password" autofocus autocomplete="current-password"></label>
    <button type="submit">Přihlásit</button></form></main></body></html>
    """;

app.MapGet("/login", () => Results.Content(LoginHtml(null), "text/html; charset=utf-8")).AllowAnonymous();
app.MapPost("/login", async (HttpContext ctx) =>
{
    var form = await ctx.Request.ReadFormAsync();
    var given = Encoding.UTF8.GetBytes(form["password"].ToString());
    var expected = Encoding.UTF8.GetBytes(operatorPassword);
    // Porovnání hashů, aby doba odpovědi neprozradila délku ani obsah hesla.
    if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(given), SHA256.HashData(expected)))
    {
        await Task.Delay(500);
        return Results.Content(LoginHtml("Nesprávné heslo."), "text/html; charset=utf-8", statusCode: 401);
    }
    var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "provozovatel")], CookieAuthenticationDefaults.AuthenticationScheme));
    await ctx.SignInAsync(principal);
    return Results.Redirect("/");
}).AllowAnonymous().DisableAntiforgery();
app.MapPost("/logout", async (HttpContext ctx) => { await ctx.SignOutAsync(); return Results.Redirect("/login"); }).DisableAntiforgery();

app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
app.MapControlApi();

app.Run();
