using System.Text.Json;

namespace OrdoHuberti.Shared.Services;

/// <summary>Výpočet rozlohy obrysu zadaného jako GeoJSON Polygon (souřadnice [délka, šířka] ve stupních).</summary>
public static class GeoArea
{
    private const double EarthRadiusM = 6371008.8;

    /// <summary>Načte vnější obrys; vrátí null, když JSON není platný Polygon s alespoň třemi různými vrcholy.</summary>
    public static List<(double Lon, double Lat)>? ParseRing(string? geoJson)
    {
        if (string.IsNullOrWhiteSpace(geoJson) || geoJson.Length > 250000) return null;
        try
        {
            using var doc = JsonDocument.Parse(geoJson);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("type", out var type) || type.GetString() != "Polygon" ||
                !root.TryGetProperty("coordinates", out var rings) || rings.ValueKind != JsonValueKind.Array || rings.GetArrayLength() < 1)
                return null;
            var points = new List<(double, double)>();
            foreach (var point in rings[0].EnumerateArray())
            {
                if (point.ValueKind != JsonValueKind.Array || point.GetArrayLength() != 2 ||
                    !point[0].TryGetDouble(out var lon) || !double.IsFinite(lon) || Math.Abs(lon) > 180 ||
                    !point[1].TryGetDouble(out var lat) || !double.IsFinite(lat) || Math.Abs(lat) > 85.05112878)
                    return null;
                points.Add((lon, lat));
            }
            if (points.Count > 1 && points[0] == points[^1]) points.RemoveAt(points.Count - 1);
            return points.Distinct().Count() >= 3 ? points : null;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    /// <summary>Rozloha v hektarech (místní rovinné promítnutí; pro plochy lečí o stovkách hektarů dostatečně přesné).</summary>
    public static double Hectares(IReadOnlyList<(double Lon, double Lat)> ring)
    {
        if (ring.Count < 3) return 0;
        var lat0 = ring.Average(p => p.Lat) * Math.PI / 180;
        var kx = EarthRadiusM * Math.Cos(lat0) * Math.PI / 180;
        var ky = EarthRadiusM * Math.PI / 180;
        double sum = 0;
        var origin = ring[0];
        for (var i = 0; i < ring.Count; i++)
        {
            var a = ring[i];
            var b = ring[(i + 1) % ring.Count];
            sum += (a.Lon - origin.Lon) * kx * ((b.Lat - origin.Lat) * ky) - (b.Lon - origin.Lon) * kx * ((a.Lat - origin.Lat) * ky);
        }
        return Math.Abs(sum) / 2 / 10000;
    }

    public static double Hectares(string? geoJson) => ParseRing(geoJson) is { } ring ? Hectares(ring) : 0;
}
