using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using OrdoHuberti.Data;
using OrdoHuberti.Shared.Models;
using OrdoHuberti.Shared.Services;
using OrdoHuberti.Web.Components;
using OrdoHuberti.Web.Services;

var builder = WebApplication.CreateBuilder(args);
var isDemo = builder.Configuration.GetValue<bool>("Demo:Enabled");

var dataDirectory = builder.Configuration["DataDirectory"] is { Length: > 0 } configured
    ? Path.GetFullPath(configured, builder.Environment.ContentRootPath)
    : Path.Combine(builder.Environment.ContentRootPath, "App_Data");
Directory.CreateDirectory(dataDirectory);
var paths = new ServerPaths(dataDirectory);
builder.Services.AddSingleton(paths);

// Na Azure App Service je /home síťový disk: tam nastavte Sqlite__JournalMode=DELETE.
var journalMode = builder.Configuration["Sqlite:JournalMode"];

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// Add device-specific services used by the OrdoHuberti.Shared project
builder.Services.AddSingleton<IFormFactor, FormFactor>();
builder.Services.AddOrdoWeather();
builder.Services.AddOrdoUi();
builder.Services.AddSingleton(new AdditionalRouteAssemblies(typeof(App).Assembly));

builder.Services.AddOrdoHuberti(o =>
{
    o.DatabasePath = paths.AppDatabase;
    o.JournalMode = journalMode;
    o.SeedDemoData = builder.Environment.IsDevelopment() && !isDemo;
    o.CreateDefaultTenant = !isDemo;
    o.OwnerEmail = builder.Configuration["Honitby:OwnerEmail"];
});

// Přihlašovací účty jsou v samostatné databázi; role a údaje o členech v hlavní.
builder.Services.AddDbContext<AuthDbContext>(o =>
{
    o.UseSqlite($"Data Source={paths.IdentityDatabase};Default Timeout=30");
    if (!string.IsNullOrWhiteSpace(journalMode)) o.AddInterceptors(new SqliteJournalModeInterceptor(journalMode));
});
builder.Services.AddIdentityApiEndpoints<AppUser>(o =>
    {
        o.User.RequireUniqueEmail = true;
        o.Password.RequiredLength = 8;
        o.Password.RequireDigit = true;
        o.Password.RequireLowercase = true;
        o.Password.RequireUppercase = false;
        o.Password.RequireNonAlphanumeric = false;
        o.Lockout.MaxFailedAccessAttempts = 5;
        o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
    })
    .AddEntityFrameworkStores<AuthDbContext>()
    .AddClaimsPrincipalFactory<AppClaimsFactory>();

builder.Services.Configure<BearerTokenOptions>(IdentityConstants.BearerScheme, o =>
{
    o.BearerTokenExpiration = TimeSpan.FromHours(1);
    o.RefreshTokenExpiration = TimeSpan.FromDays(30);
});
builder.Services.ConfigureApplicationCookie(o =>
{
    o.LoginPath = "/login";
    o.AccessDeniedPath = "/";
    o.ExpireTimeSpan = TimeSpan.FromDays(14);
    o.SlidingExpiration = true;
});
builder.Services.AddHttpContextAccessor();
builder.Services.AddTransient<IClaimsTransformation, MemberClaimsTransformation>();
// Stránky přesměrovávají na /login (cookie); API pro mobil odpovídá 401 (viz ApiEndpoints).
builder.Services.AddAuthentication(o => o.DefaultChallengeScheme = IdentityConstants.ApplicationScheme);
builder.Services.AddAuthorization(Policies.Configure);
builder.Services.AddCascadingAuthenticationState();

builder.Services.AddSingleton<IAuthService, WebAuthService>();
// Aktivní honitba podle přihlášeného uživatele (přepíše výchozí jedinou honitbu).
builder.Services.AddSingleton<TenantDirectory>();
builder.Services.AddSingleton<IHonitbaDirectory>(sp => sp.GetRequiredService<TenantDirectory>());
builder.Services.AddScoped<ITenantContext, PrincipalTenantContext>();
builder.Services.AddScoped<IAccountAdmin, AccountAdmin>();
builder.Services.AddScoped<HonitbyAdmin>();
builder.Services.AddSingleton<IWelcomeMailer, WelcomeMailer>();
builder.Services.AddSingleton<PasswordLinks>();
builder.Services.Configure<DataProtectionTokenProviderOptions>(o => o.TokenLifespan = PasswordLinks.Lifetime);
builder.Services.AddScoped<ListTransferNotifier>();
builder.Services.AddScoped<DianaGameActions>();
builder.Services.AddScoped<GroundProfileService>();
builder.Services.AddScoped<GroundMapService>();
builder.Services.AddSingleton<ChatNotifier>();
builder.Services.AddScoped<ChatService>();
builder.Services.AddScoped<ILocationService, LocationService>();
builder.Services.AddScoped<LocationPrefs>();
builder.Services.AddSingleton<BackupStore>();
builder.Services.AddScoped<IServerBackup, ServerBackup>();
builder.Services.AddScoped<OrdoHuberti.Web.Services.Import.EMyslivostImporter>();
builder.Services.AddScoped<OrdoHuberti.Web.Services.FilledForms.FilledFormService>();
builder.Services.AddHttpClient<OrdoHuberti.Web.Services.Isds.IsdsClient>(c =>
    {
        c.Timeout = TimeSpan.FromSeconds(60);
        c.MaxResponseContentBufferSize = 32 * 1024 * 1024;
    })
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
builder.Services.AddScoped<OrdoHuberti.Web.Services.Isds.IsdsService>();
builder.Services.AddScoped<OrdoHuberti.Web.Services.MemberProfileService>();
builder.Services.AddSingleton<OrdoHuberti.Web.Services.TelegramService>();
builder.Services.AddHostedService<OrdoHuberti.Web.Services.TelegramLinkWorker>();
builder.Services.AddScoped<OrdoHuberti.Web.Services.BulkMessageService>();
builder.Services.AddHostedService<BackupWorker>();

// Demo: samostatná instance Webu (Demo__Enabled=true) s vlastními databázemi; zájemce si sám založí ukázkovou honitbu.
var demoOptions = builder.Configuration.GetSection("Demo").Get<DemoOptions>() ?? new DemoOptions();
builder.Services.AddSingleton(demoOptions);
builder.Services.AddSingleton<DemoCatalog>();
builder.Services.AddSingleton<DemoService>();
builder.Services.AddHostedService<DemoCleanupWorker>();

var app = builder.Build();

if (isDemo)
{
    // Demo nemá výchozí honitbu ani administrátora; jen se připraví obě databáze (DbTenantContext při vzniku migruje hlavní).
    _ = app.Services.GetRequiredService<DbTenantContext>();
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<AuthDbContext>().Database.MigrateAsync();
}
else
{
    await AccountSeeder.SeedAsync(app.Services, app.Configuration, app.Environment);
}

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}
// API vrací přímý stavový kód (401/403), ne stránku „nenalezeno“.
app.UseWhen(ctx => !ctx.Request.Path.StartsWithSegments("/api"),
    branch => branch.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true));
app.UseHttpsRedirection();

// Aplikace je česky: data, čísla a částky se zobrazují česky bez ohledu na jazyk prohlížeče.
var czech = new RequestLocalizationOptions()
    .SetDefaultCulture("cs-CZ")
    .AddSupportedCultures("cs-CZ")
    .AddSupportedUICultures("cs-CZ");
czech.RequestCultureProviders.Clear();
app.UseRequestLocalization(czech);

app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapStaticAssets();

app.MapOrdoApi();
app.MapHonitbaSwitch();
app.MapViewAsSwitch();
app.MapCsvExport();
app.MapFilledForms();
app.MapHarvestPrints();
app.MapPermitPrints();
app.MapHarvestPhotos();

if (isDemo)
{
    app.MapGet("/api/demo/honitby", (string? q, DemoCatalog catalog) =>
        Results.Ok(catalog.Search(q).Select(g => g.Label))).AllowAnonymous();

    // Správa dem z Controlu: přístup jen s klíčem Demo:AdminKey; bez klíče v konfiguraci je správa vypnutá.
    var adminKey = demoOptions.AdminKey;
    var admin = app.MapGroup("/api/demo-admin").AllowAnonymous();
    admin.AddEndpointFilter(async (ctx, next) =>
    {
        var header = ctx.HttpContext.Request.Headers.Authorization.ToString();
        if (string.IsNullOrEmpty(adminKey) || adminKey.Length < 24) return Results.NotFound();
        var given = header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? header[7..].Trim() : "";
        var same = System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
            System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(given)),
            System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(adminKey)));
        if (!same)
        {
            await Task.Delay(500);
            return Results.Unauthorized();
        }
        return await next(ctx);
    });
    admin.MapGet("/signups", async (DemoService demo) => Results.Ok(await demo.ListAsync()));
    admin.MapPost("/signups/{id:guid}/extend", async (Guid id, int? days, DemoService demo) =>
    {
        var to = await demo.ExtendAsync(id, Math.Clamp(days ?? 30, 1, 365));
        return to is null ? Results.NotFound() : Results.Ok(new { expiresAt = to });
    });
    admin.MapDelete("/signups/{id:guid}", async (Guid id, DemoService demo) => await demo.DeleteAsync(id) ? Results.NoContent() : Results.NotFound());
    admin.MapGet("/signups/{id:guid}/export", async (Guid id, DemoService demo) =>
    {
        var path = await demo.ExportAsync(id);
        if (path is null) return Results.NotFound();
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.DeleteOnClose);
        return Results.File(stream, "application/vnd.sqlite3", "honitba.db");
    });
}

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode()
    .AddAdditionalAssemblies(
        typeof(OrdoHuberti.Shared._Imports).Assembly);

app.Run();
