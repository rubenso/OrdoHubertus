using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OrdoHuberti.Shared.Models;
using OrdoHuberti.Shared.Services;

namespace OrdoHuberti.Data;

public static class ServiceCollectionExtensions
{
    /// <summary>Registruje databázi (EF Core + SQLite), aktivní spolek a datové služby.</summary>
    public static IServiceCollection AddOrdoHuberti(this IServiceCollection services, Action<OrdoDataOptions> configure)
    {
        var options = new OrdoDataOptions();
        configure(options);

        services.AddSingleton(options);
        services.AddDbContextFactory<AppDbContext>(o =>
        {
            o.UseSqlite($"Data Source={options.DatabasePath};Default Timeout=30");
            if (!string.IsNullOrWhiteSpace(options.JournalMode)) o.AddInterceptors(new SqliteJournalModeInterceptor(options.JournalMode));
        });

        services.AddSingleton<DbTenantContext>();
        services.AddSingleton<ITenantContext>(sp => sp.GetRequiredService<DbTenantContext>());
        services.AddSingleton<LocalSyncStore>();
        services.AddScoped<SyncServer>();

        services.AddScoped<IMemberService, EfMemberService>();
        services.AddScoped<IEventService, EfEventService>();
        services.AddScoped<IHarvestService, EfHarvestService>();
        services.AddScoped<IHarvestPhotoService, EfHarvestPhotoService>();
        services.AddScoped<IGroundService, EfGroundService>();
        services.AddScoped<IGameCatalogService, EfGameCatalogService>();
        services.AddScoped(typeof(ICrudService<>), typeof(EfCrudService<>));
        services.AddScoped<ICrudService<LookupLabel>, EfLookupLabelService>();
        services.AddScoped<ICrudService<MeetingPlace>, EfMeetingPlaceService>();
        services.AddScoped<ICrudService<PointReservation>, EfReservationService>();
        return services;
    }
}
