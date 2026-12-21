using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using MudBlazor.Services;

namespace OrdoHuberti.Shared.Services;

public static class UiServiceCollectionExtensions
{
    /// <summary>Služby MudBlazoru (dialogy, oznámení, popovery).</summary>
    public static IServiceCollection AddOrdoUi(this IServiceCollection services)
    {
        services.AddScoped<DianaDataAnswers>();
        return services.AddMudServices(c =>
        {
            c.SnackbarConfiguration.PositionClass = Defaults.Classes.Position.BottomRight;
            c.SnackbarConfiguration.VisibleStateDuration = 3000;
        });
    }
}

/// <summary>Barevné téma společné pro web i mobil.</summary>
public static class OrdoTheme
{
    /// <summary>České formátování čísel; MudNumericField jinak používá tečku místo čárky.</summary>
    public static readonly System.Globalization.CultureInfo Czech = System.Globalization.CultureInfo.GetCultureInfo("cs-CZ");

    public static readonly MudTheme Theme = new()
    {
        PaletteLight = new PaletteLight
        {
            Primary = "#2f5d3a",
            Secondary = "#a0722f",
            Tertiary = "#2a9d8f",
            AppbarBackground = "#2f5d3a",
        },
        Typography = new Typography
        {
            // Systémové písmo: nic se nestahuje z internetu a funguje i offline v mobilní aplikaci.
            Default = new DefaultTypography { FontFamily = ["system-ui", "Segoe UI", "Helvetica Neue", "Arial", "sans-serif"] },
        },
    };
}
