using System.Text.Json;

namespace OrdoHuberti.Shared.Services;

/// <summary>Vzdálenost bodu od hranice honitby zadané jako GeoJSON (Polygon, MultiPolygon, Feature, FeatureCollection).</summary>
public static class BoundaryGeometry
{
    /// <summary>
    /// Vrací null (hranice není nastavená nebo je nečitelná), 0 (bod je uvnitř) nebo vzdálenost k nejbližší hraně v metrech.
    /// Otvor uvnitř polygonu (obora) je mimo honitbu.
    /// </summary>
    public static double? DistanceOutsideMeters(string? geoJson, double lat, double lon)
    {
        if (string.IsNullOrWhiteSpace(geoJson)) return null;
        List<List<List<(double X, double Y)>>> polygons;
        try
        {
            using var doc = JsonDocument.Parse(geoJson);
            polygons = new();
            Collect(doc.RootElement, polygons);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            return null;
        }
        if (polygons.Count == 0) return null;

        if (polygons.Any(p => p.Count > 0 && InRing(p[0], lon, lat) && !p.Skip(1).Any(h => InRing(h, lon, lat)))) return 0;

        var kx = 111320 * Math.Cos(lat * Math.PI / 180);
        const double ky = 110540;
        var best = double.PositiveInfinity;
        foreach (var poly in polygons)
            foreach (var ring in poly)
                for (var i = 1; i < ring.Count; i++)
                {
                    var ax = (ring[i - 1].X - lon) * kx; var ay = (ring[i - 1].Y - lat) * ky;
                    var bx = (ring[i].X - lon) * kx; var by = (ring[i].Y - lat) * ky;
                    var dx = bx - ax; var dy = by - ay; var len2 = dx * dx + dy * dy;
                    var t = len2 > 0 ? Math.Max(0, Math.Min(1, -(ax * dx + ay * dy) / len2)) : 0;
                    best = Math.Min(best, Math.Sqrt((ax + t * dx) * (ax + t * dx) + (ay + t * dy) * (ay + t * dy)));
                }
        return double.IsFinite(best) ? best : null;
    }

    private static void Collect(JsonElement g, List<List<List<(double X, double Y)>>> into)
    {
        if (g.ValueKind != JsonValueKind.Object || !g.TryGetProperty("type", out var typeEl)) return;
        switch (typeEl.GetString())
        {
            case "FeatureCollection":
                if (g.TryGetProperty("features", out var features))
                    foreach (var f in features.EnumerateArray()) Collect(f, into);
                break;
            case "Feature":
                if (g.TryGetProperty("geometry", out var geom)) Collect(geom, into);
                break;
            case "Polygon":
                into.Add(ReadPolygon(g.GetProperty("coordinates")));
                break;
            case "MultiPolygon":
                foreach (var p in g.GetProperty("coordinates").EnumerateArray()) into.Add(ReadPolygon(p));
                break;
        }
    }

    private static List<List<(double X, double Y)>> ReadPolygon(JsonElement rings) =>
        rings.EnumerateArray()
            .Select(r => r.EnumerateArray().Select(c => (c[0].GetDouble(), c[1].GetDouble())).ToList())
            .ToList();

    private static bool InRing(List<(double X, double Y)> ring, double lon, double lat)
    {
        var inside = false;
        for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
        {
            var (xi, yi) = ring[i];
            var (xj, yj) = ring[j];
            if ((yi > lat) != (yj > lat) && lon < (xj - xi) * (lat - yi) / (yj - yi) + xi) inside = !inside;
        }
        return inside;
    }
}
