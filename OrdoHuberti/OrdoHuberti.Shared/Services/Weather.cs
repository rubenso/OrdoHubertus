using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;

namespace OrdoHuberti.Shared.Services;

public record WeatherNow(double TempC, double FeelsLikeC, int Code, double WindKmh, double GustKmh, int WindFromDeg,
    double PrecipMm, int CloudPct, int HumidityPct, double PressureHPa, bool IsDay);

public record WeatherDay(DateOnly Date, int Code, double TempMax, double TempMin, double PrecipMm, int PrecipProbPct,
    double WindMaxKmh, int WindFromDeg, TimeOnly? Sunrise, TimeOnly? Sunset);

public record WeatherHour(DateTime Time, double TempC, int Code, int PrecipProbPct, double PrecipMm, double WindKmh, bool IsDay);

/// <param name="LocalNow">Aktuální místní čas honitby (server může běžet v jiném pásmu).</param>
public record WeatherReport(double Latitude, double Longitude, DateTime FetchedAtUtc, DateTime LocalNow, WeatherNow Now,
    IReadOnlyList<WeatherDay> Days, IReadOnlyList<WeatherHour> Hours);

/// <summary>Předpověď počasí pro zadané GPS souřadnice.</summary>
public interface IWeatherService
{
    /// <summary>Vrátí předpověď, nebo null, když ji není možné získat (bez připojení, chyba služby).</summary>
    Task<WeatherReport?> GetAsync(double latitude, double longitude, CancellationToken ct = default);
}

/// <summary>Předpověď z Open-Meteo (bez API klíče). Výsledek se pro stejné místo drží 30 minut.</summary>
public sealed class OpenMeteoWeatherService : IWeatherService
{
    private static readonly TimeSpan CacheFor = TimeSpan.FromMinutes(30);
    private readonly HttpClient _http;
    private readonly ConcurrentDictionary<string, WeatherReport> _cache = new();

    public OpenMeteoWeatherService(HttpClient http) => _http = http;

    public async Task<WeatherReport?> GetAsync(double latitude, double longitude, CancellationToken ct = default)
    {
        // Zaokrouhlení na ~1 km, aby se cache sdílela a poloha honitby se zbytečně nezpřesňovala.
        var key = $"{latitude:F2}|{longitude:F2}";
        if (_cache.TryGetValue(key, out var cached) && DateTime.UtcNow - cached.FetchedAtUtc < CacheFor) return cached;

        try
        {
            var ci = CultureInfo.InvariantCulture;
            var url = "https://api.open-meteo.com/v1/forecast"
                + $"?latitude={latitude.ToString("F4", ci)}&longitude={longitude.ToString("F4", ci)}"
                + "&current=temperature_2m,apparent_temperature,relative_humidity_2m,precipitation,weather_code,cloud_cover,pressure_msl,wind_speed_10m,wind_direction_10m,wind_gusts_10m,is_day"
                + "&daily=weather_code,temperature_2m_max,temperature_2m_min,precipitation_sum,precipitation_probability_max,wind_speed_10m_max,wind_direction_10m_dominant,sunrise,sunset"
                + "&hourly=temperature_2m,weather_code,precipitation_probability,precipitation,wind_speed_10m,is_day"
                + "&timezone=auto&forecast_days=2&wind_speed_unit=kmh";

            using var response = await _http.GetAsync(url, ct);
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            var report = Parse(doc.RootElement, latitude, longitude);
            _cache[key] = report;
            return report;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            if (ct.IsCancellationRequested) throw;
            // Při výpadku raději ukážeme starší předpověď než nic.
            return _cache.TryGetValue(key, out var old) ? old : null;
        }
    }

    internal static WeatherReport Parse(JsonElement root, double lat, double lon)
    {
        var c = root.GetProperty("current");
        var now = new WeatherNow(
            D(c, "temperature_2m"), D(c, "apparent_temperature"), (int)D(c, "weather_code"),
            D(c, "wind_speed_10m"), D(c, "wind_gusts_10m"), (int)D(c, "wind_direction_10m"),
            D(c, "precipitation"), (int)D(c, "cloud_cover"), (int)D(c, "relative_humidity_2m"),
            D(c, "pressure_msl"), c.GetProperty("is_day").GetInt32() == 1);

        var d = root.GetProperty("daily");
        var times = d.GetProperty("time");
        var days = new List<WeatherDay>();
        for (var i = 0; i < times.GetArrayLength(); i++)
        {
            days.Add(new WeatherDay(
                DateOnly.ParseExact(times[i].GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture),
                (int)A(d, "weather_code", i), A(d, "temperature_2m_max", i), A(d, "temperature_2m_min", i),
                A(d, "precipitation_sum", i), (int)A(d, "precipitation_probability_max", i),
                A(d, "wind_speed_10m_max", i), (int)A(d, "wind_direction_10m_dominant", i),
                T(d, "sunrise", i), T(d, "sunset", i)));
        }

        var hours = new List<WeatherHour>();
        if (root.TryGetProperty("hourly", out var h) && h.TryGetProperty("time", out var hTimes))
        {
            for (var i = 0; i < hTimes.GetArrayLength(); i++)
            {
                if (!DateTime.TryParse(hTimes[i].GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var t)) continue;
                hours.Add(new WeatherHour(t, A(h, "temperature_2m", i), (int)A(h, "weather_code", i),
                    (int)A(h, "precipitation_probability", i), A(h, "precipitation", i), A(h, "wind_speed_10m", i), A(h, "is_day", i) >= 1));
            }
        }

        var localNow = c.TryGetProperty("time", out var ct) && DateTime.TryParse(ct.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedNow)
            ? parsedNow : DateTime.Now;
        return new WeatherReport(lat, lon, DateTime.UtcNow, localNow, now, days, hours);
    }

    // Chybějící nebo null hodnoty (např. pravděpodobnost srážek) se čtou jako 0.
    private static double D(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : 0;

    private static double A(JsonElement e, string name, int i) =>
        e.TryGetProperty(name, out var arr) && i < arr.GetArrayLength() && arr[i].ValueKind == JsonValueKind.Number ? arr[i].GetDouble() : 0;

    private static TimeOnly? T(JsonElement e, string name, int i) =>
        e.TryGetProperty(name, out var arr) && i < arr.GetArrayLength() && arr[i].GetString() is { Length: > 10 } s
            && DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt)
            ? TimeOnly.FromDateTime(dt) : null;
}

public static class WeatherServiceCollectionExtensions
{
    public static IServiceCollection AddOrdoWeather(this IServiceCollection services) =>
        services.AddSingleton<IWeatherService>(_ => new OpenMeteoWeatherService(new HttpClient { Timeout = TimeSpan.FromSeconds(10) }));
}

/// <summary>Texty a symboly počasí, světové strany a fáze měsíce.</summary>
public static class WeatherText
{
    public static (string Icon, string Text) Describe(int code, bool isDay = true) => code switch
    {
        0 => (isDay ? "☀️" : "🌙", "Jasno"),
        1 => (isDay ? "🌤️" : "🌙", "Převážně jasno"),
        2 => ("⛅", "Polojasno"),
        3 => ("☁️", "Zataženo"),
        45 or 48 => ("🌫️", "Mlha"),
        51 or 53 or 55 => ("🌦️", "Mrholení"),
        56 or 57 => ("🌧️", "Namrzající mrholení"),
        61 => ("🌧️", "Slabý déšť"),
        63 => ("🌧️", "Déšť"),
        65 => ("🌧️", "Silný déšť"),
        66 or 67 => ("🌧️", "Namrzající déšť"),
        71 => ("🌨️", "Slabé sněžení"),
        73 => ("🌨️", "Sněžení"),
        75 => ("❄️", "Silné sněžení"),
        77 => ("🌨️", "Sněhová zrna"),
        80 or 81 or 82 => ("🌦️", "Přeháňky"),
        85 or 86 => ("🌨️", "Sněhové přeháňky"),
        95 => ("⛈️", "Bouřka"),
        96 or 99 => ("⛈️", "Bouřka s krupobitím"),
        _ => ("🌡️", "Neurčeno")
    };

    private static readonly string[] Compass = { "S", "SV", "V", "JV", "J", "JZ", "Z", "SZ" };

    /// <summary>Světová strana, ze které vítr vane (stupně od severu).</summary>
    public static string WindFrom(int degrees) => Compass[(int)Math.Round(((degrees % 360) + 360) % 360 / 45.0) % 8];

    private static readonly string[] MoonNames =
    {
        "Nov", "Dorůstající srp", "První čtvrt", "Dorůstající měsíc", "Úplněk", "Couvající měsíc", "Poslední čtvrt", "Couvající srp"
    };
    private static readonly string[] MoonIcons = { "🌑", "🌒", "🌓", "🌔", "🌕", "🌖", "🌗", "🌘" };

    /// <summary>Přibližná fáze měsíce (přesnost řádu dne) a podíl osvětlení v procentech.</summary>
    public static (string Icon, string Name, int IlluminationPct) Moon(DateOnly date)
    {
        const double synodic = 29.530588853;
        var reference = new DateTime(2000, 1, 6, 18, 14, 0, DateTimeKind.Utc); // známý nov
        var days = (date.ToDateTime(new TimeOnly(12, 0)) - reference).TotalDays;
        var age = ((days % synodic) + synodic) % synodic;
        var index = (int)Math.Floor(age / synodic * 8 + 0.5) % 8;
        var illumination = (int)Math.Round((1 - Math.Cos(2 * Math.PI * age / synodic)) / 2 * 100);
        return (MoonIcons[index], MoonNames[index], illumination);
    }

    /// <summary>Datum nejbližšího novu a úplňku po zadaném dni (přesnost řádu dne).</summary>
    public static (DateOnly NextNew, DateOnly NextFull) MoonNext(DateOnly date)
    {
        const double synodic = 29.530588853;
        var reference = new DateTime(2000, 1, 6, 18, 14, 0, DateTimeKind.Utc);
        var days = (date.ToDateTime(new TimeOnly(12, 0)) - reference).TotalDays;
        var age = ((days % synodic) + synodic) % synodic;
        var toNew = (int)Math.Round(synodic - age);
        var toFull = (int)Math.Round(((synodic / 2 - age) % synodic + synodic) % synodic);
        return (date.AddDays(toNew), date.AddDays(toFull));
    }
}

/// <summary>Poloha honitby pro předpověď.</summary>
public static class GroundLocation
{
    /// <summary>Střed mapy honitby; když chybí, střed obdélníku kolem hranice z GeoJSON.</summary>
    public static (double Lat, double Lon)? Resolve(double? mapLat, double? mapLon, string? boundaryGeoJson)
    {
        if (mapLat is { } la && mapLon is { } lo) return (la, lo);
        if (string.IsNullOrWhiteSpace(boundaryGeoJson)) return null;
        try
        {
            using var doc = JsonDocument.Parse(boundaryGeoJson);
            double minLa = 90, maxLa = -90, minLo = 180, maxLo = -180;
            var found = false;
            Walk(doc.RootElement);
            return found ? ((minLa + maxLa) / 2, (minLo + maxLo) / 2) : null;

            void Walk(JsonElement e)
            {
                if (e.ValueKind == JsonValueKind.Object)
                {
                    foreach (var p in e.EnumerateObject()) Walk(p.Value);
                }
                else if (e.ValueKind == JsonValueKind.Array)
                {
                    // Souřadnice v GeoJSON jsou [délka, šířka].
                    if (e.GetArrayLength() >= 2 && e[0].ValueKind == JsonValueKind.Number && e[1].ValueKind == JsonValueKind.Number)
                    {
                        var lon = e[0].GetDouble();
                        var lat = e[1].GetDouble();
                        minLa = Math.Min(minLa, lat); maxLa = Math.Max(maxLa, lat);
                        minLo = Math.Min(minLo, lon); maxLo = Math.Max(maxLo, lon);
                        found = true;
                    }
                    else
                    {
                        foreach (var item in e.EnumerateArray()) Walk(item);
                    }
                }
            }
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
