using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Logging;
using OrdoHuberti.Data;
using OrdoHuberti.Services;
using OrdoHuberti.Shared.Models;
using OrdoHuberti.Shared.Services;

namespace OrdoHuberti
{
    public static class MauiProgram
    {
        public static MauiApp CreateMauiApp()
        {
            var builder = MauiApp.CreateBuilder();
            builder
                .UseMauiApp<App>()
                .ConfigureFonts(fonts =>
                {
                    fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                });

            // Add device-specific services used by the OrdoHuberti.Shared project
            builder.Services.AddSingleton<IFormFactor, FormFactor>();
            builder.Services.AddSingleton<IPhotoCapture, PhotoCapture>();
            builder.Services.AddOrdoWeather();
                        builder.Services.AddOrdoUi();

            // Zařízení má jen kopii dat svého spolku; spolek i členy dostane synchronizací po přihlášení.
            builder.Services.AddOrdoHuberti(o =>
            {
                o.DatabasePath = Path.Combine(FileSystem.AppDataDirectory, "ordohuberti.db");
                o.ClientMode = true;
                o.CreateDefaultTenant = false;
                o.SeedDemoData = false;
            });

            builder.Services.AddAuthorizationCore(Policies.Configure);
            builder.Services.AddSingleton<ApiClient>();
            builder.Services.AddScoped<AuthenticationStateProvider, MobileAuthStateProvider>();
            builder.Services.AddSingleton<SyncCoordinator>();
            builder.Services.AddSingleton<ISyncService>(sp => sp.GetRequiredService<SyncCoordinator>());
            builder.Services.AddSingleton<IAuthService, MobileAuthService>();
            builder.Services.AddSingleton<IBackupService, MobileBackupService>();
            builder.Services.AddScoped<OrdoHuberti.Shared.Services.ListTransferNotifier>();

            builder.Services.AddMauiBlazorWebView();

#if DEBUG
            builder.Services.AddBlazorWebViewDeveloperTools();
            builder.Logging.AddDebug();
#endif

            var app = builder.Build();
            app.Services.GetRequiredService<SyncCoordinator>().Start();
            return app;
        }
    }
}
