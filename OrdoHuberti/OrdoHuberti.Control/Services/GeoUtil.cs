using System.Text.Json;

namespace OrdoHuberti.Control.Services;

/// <summary>Jeden polygon: první prstenec je vnější hranice, další jsou díry. Souřadnice (X = lon, Y = lat) v EPSG:4326.</summary>
public sealed class GeoPolygon(List<List<(double X, double Y)>> rings)
{
    public List<List<(double X, double Y)>> Rings { get; } = rings;
}

public sealed record GeoBounds(double MinLon, double MinLat, double MaxLon, double MaxLat);

public static class GeoUtil
{
    public static List<GeoPolygon> ParseGeometry(JsonElement geometry)
    {
        var result = new List<GeoPolygon>();
        Collect(geometry, result);
        return result.Where(p => p.Rings.Count > 0 && p.Rings[0].Count >= 4).ToList();
    }

    // Polygon, MultiPolygon i GeometryCollection (část honiteb je ve zdroji vícedílná jako kolekce polygonů). Body a linie se ignorují.
    private static void Collect(JsonElement geometry, List<GeoPolygon> result)
    {
        if (geometry.ValueKind != JsonValueKind.Object || !geometry.TryGetProperty("type", out var t)) return;
        switch (t.GetString())
        {
            case "Polygon" when geometry.TryGetProperty("coordinates", out var c): result.Add(ParsePolygon(c)); break;
            case "MultiPolygon" when geometry.TryGetProperty("coordinates", out var c):
                foreach (var p in c.EnumerateArray()) result.Add(ParsePolygon(p));
                break;
            case "GeometryCollection" when geometry.TryGetProperty("geometries", out var gs):
                foreach (var g in gs.EnumerateArray()) Collect(g, result);
                break;
        }
    }

    private static GeoPolygon ParsePolygon(JsonElement rings)
    {
        var list = new List<List<(double, double)>>();
        foreach (var ring in rings.EnumerateArray())
        {
            var pts = new List<(double, double)>();
            foreach (var pt in ring.EnumerateArray()) pts.Add((pt[0].GetDouble(), pt[1].GetDouble()));
            list.Add(pts);
        }
        return new GeoPolygon(list);
    }

    /// <summary>SVG cesta pro náhled hranice (jednoduchá projekce s korekcí podle zeměpisné šířky, vyplnění even-odd kvůli dírám).</summary>
    public static string? ToSvgPath(string geoJson, double width, double height, double padding = 8)
    {
        using var doc = JsonDocument.Parse(geoJson);
        var polys = ParseGeometry(doc.RootElement);
        if (polys.Count == 0) return null;
        var b = Bounds(polys);
        var k = Math.Cos((b.MinLat + b.MaxLat) / 2 * Math.PI / 180);
        var w = Math.Max((b.MaxLon - b.MinLon) * k, 1e-9);
        var h = Math.Max(b.MaxLat - b.MinLat, 1e-9);
        var scale = Math.Min((width - 2 * padding) / w, (height - 2 * padding) / h);
        var offX = (width - w * scale) / 2;
        var offY = (height - h * scale) / 2;
        var sb = new System.Text.StringBuilder();
        foreach (var p in polys)
            foreach (var ring in p.Rings)
            {
                for (var i = 0; i < ring.Count; i++)
                {
                    var x = offX + (ring[i].X - b.MinLon) * k * scale;
                    var y = offY + (b.MaxLat - ring[i].Y) * scale;
                    sb.Append(i == 0 ? 'M' : 'L').Append(x.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)).Append(' ')
                      .Append(y.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)).Append(' ');
                }
                sb.Append("Z ");
            }
        return sb.ToString();
    }

    public static GeoBounds Bounds(IEnumerable<GeoPolygon> polygons)
    {
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        foreach (var p in polygons)
            foreach (var (x, y) in p.Rings[0])
            { if (x < minX) minX = x; if (x > maxX) maxX = x; if (y < minY) minY = y; if (y > maxY) maxY = y; }
        return new GeoBounds(minX, minY, maxX, maxY);
    }

    /// <summary>Navržený zoom (Leaflet/web mercator) tak, aby se bbox vešel do mapy cca 800×500 px.</summary>
    public static int SuggestZoom(GeoBounds b)
    {
        const double w = 800, h = 500;
        static double Y(double lat) => Math.Log(Math.Tan(Math.PI / 4 + lat * Math.PI / 360)) / Math.PI;
        var lonZoom = Math.Log2(360 * w / (256 * Math.Max(b.MaxLon - b.MinLon, 1e-6)));
        var latZoom = Math.Log2(2 * h / (256 * Math.Max(Y(b.MaxLat) - Y(b.MinLat), 1e-9)));
        return Math.Clamp((int)Math.Floor(Math.Min(lonZoom, latZoom)), 8, 17);
    }

    // ---------- zjednodušení (Douglas-Peucker v metrech) ----------

    public static List<GeoPolygon> Simplify(List<GeoPolygon> polygons, double toleranceMeters)
    {
        var result = new List<GeoPolygon>();
        foreach (var poly in polygons)
        {
            var rings = new List<List<(double X, double Y)>>();
            for (var i = 0; i < poly.Rings.Count; i++)
            {
                var s = SimplifyRing(poly.Rings[i], toleranceMeters);
                if (s.Count >= 4) rings.Add(s);
                else if (i == 0) { rings.Add(poly.Rings[0].Select(p => (Math.Round(p.X, 6), Math.Round(p.Y, 6))).ToList()); } // vnější hranici nikdy neztratíme
            }
            if (rings.Count > 0) result.Add(new GeoPolygon(rings));
        }
        return result;
    }

    private static List<(double X, double Y)> SimplifyRing(List<(double X, double Y)> ring, double tol)
    {
        // Prstenec je uzavřený (první = poslední bod); rozdělíme ho v nejvzdálenějším bodě od prvního, aby DP měl dvě otevřené linie.
        var pts = ring.Count > 1 && ring[0] == ring[^1] ? ring.Take(ring.Count - 1).ToList() : ring.ToList();
        if (pts.Count < 3) return [];
        var lat0 = pts.Average(p => p.Y);
        var kx = 111320.0 * Math.Cos(lat0 * Math.PI / 180);
        const double ky = 110574.0;
        var m = pts.Select(p => (X: p.X * kx, Y: p.Y * ky)).ToArray();

        var far = 0; double best = -1;
        for (var i = 1; i < m.Length; i++)
        {
            var d = (m[i].X - m[0].X) * (m[i].X - m[0].X) + (m[i].Y - m[0].Y) * (m[i].Y - m[0].Y);
            if (d > best) { best = d; far = i; }
        }
        var keep = new bool[m.Length];
        keep[0] = keep[far] = true;
        Dp(m, 0, far, tol, keep);
        Dp(m, far, m.Length, tol, keep, closeToStart: true);

        var outRing = new List<(double X, double Y)>();
        for (var i = 0; i < m.Length; i++) if (keep[i]) outRing.Add((Math.Round(pts[i].X, 6), Math.Round(pts[i].Y, 6)));
        if (outRing.Count < 3) return [];
        outRing.Add(outRing[0]);
        return outRing;
    }

    // Iterativní DP nad úsekem [from, to]; při closeToStart je koncový bod to == m.Length a odpovídá bodu 0.
    private static void Dp((double X, double Y)[] m, int from, int to, double tol, bool[] keep, bool closeToStart = false)
    {
        (double X, double Y) At(int i) => m[i == m.Length ? 0 : i];
        var stack = new Stack<(int A, int B)>();
        stack.Push((from, to));
        while (stack.Count > 0)
        {
            var (a, b) = stack.Pop();
            if (b - a < 2) continue;
            var pa = At(a); var pb = At(b);
            double maxD = -1; var idx = -1;
            for (var i = a + 1; i < b; i++)
            {
                var d = PointSegmentDistance(m[i], pa, pb);
                if (d > maxD) { maxD = d; idx = i; }
            }
            if (maxD > tol) { keep[idx] = true; stack.Push((a, idx)); stack.Push((idx, b)); }
        }
    }

    private static double PointSegmentDistance((double X, double Y) p, (double X, double Y) a, (double X, double Y) b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y;
        var len2 = dx * dx + dy * dy;
        var t = len2 == 0 ? 0 : Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len2, 0, 1);
        double ex = p.X - (a.X + t * dx), ey = p.Y - (a.Y + t * dy);
        return Math.Sqrt(ex * ex + ey * ey);
    }

    public static string ToGeoJson(List<GeoPolygon> polygons)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            w.WriteString("type", polygons.Count == 1 ? "Polygon" : "MultiPolygon");
            w.WritePropertyName("coordinates");
            if (polygons.Count == 1) WritePolygon(w, polygons[0]);
            else { w.WriteStartArray(); foreach (var p in polygons) WritePolygon(w, p); w.WriteEndArray(); }
            w.WriteEndObject();
        }
        return System.Text.Encoding.UTF8.GetString(ms.ToArray());
    }

    private static void WritePolygon(Utf8JsonWriter w, GeoPolygon p)
    {
        w.WriteStartArray();
        foreach (var ring in p.Rings)
        {
            w.WriteStartArray();
            foreach (var (x, y) in ring) { w.WriteStartArray(); w.WriteNumberValue(Math.Round(x, 6)); w.WriteNumberValue(Math.Round(y, 6)); w.WriteEndArray(); }
            w.WriteEndArray();
        }
        w.WriteEndArray();
    }

    // ---------- vnitřní bod ----------

    public static bool Contains(List<GeoPolygon> polygons, double x, double y)
        => polygons.Any(p => InRing(p.Rings[0], x, y) && !p.Rings.Skip(1).Any(h => InRing(h, x, y)));

    private static bool InRing(List<(double X, double Y)> ring, double x, double y)
    {
        var inside = false;
        for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
            if ((ring[i].Y > y) != (ring[j].Y > y) && x < (ring[j].X - ring[i].X) * (y - ring[i].Y) / (ring[j].Y - ring[i].Y) + ring[i].X) inside = !inside;
        return inside;
    }

    /// <summary>
    /// Bod uvnitř plochy: pól nepřístupnosti (polylabel) největšího polygonu. Počítá se v souřadnicích přeškálovaných
    /// podle zeměpisné šířky, přesnost cca 10 m. Vrací (lon, lat).
    /// </summary>
    public static (double Lon, double Lat) InteriorPoint(List<GeoPolygon> polygons)
    {
        var main = polygons.OrderByDescending(p => Math.Abs(RingArea(p.Rings[0]))).First();
        var kx = Math.Cos(main.Rings[0].Average(p => p.Y) * Math.PI / 180);
        var rings = main.Rings.Select(r => r.Select(p => (X: p.X * kx, Y: p.Y)).ToList()).ToList();

        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        foreach (var (x, y) in rings[0]) { minX = Math.Min(minX, x); maxX = Math.Max(maxX, x); minY = Math.Min(minY, y); maxY = Math.Max(maxY, y); }
        double width = maxX - minX, height = maxY - minY, cellSize = Math.Min(width, height);
        if (cellSize <= 0) return (main.Rings[0][0].X, main.Rings[0][0].Y);
        var h0 = cellSize / 2;
        const double precision = 1e-4; // ~10 m

        var queue = new PriorityQueue<Cell, double>();
        for (var x = minX; x < maxX; x += cellSize)
            for (var y = minY; y < maxY; y += cellSize) Enqueue(new Cell(x + h0, y + h0, h0, rings));

        var best = new Cell(minX + width / 2, minY + height / 2, 0, rings);
        var centroid = RingCentroid(rings[0]);
        var cc = new Cell(centroid.X, centroid.Y, 0, rings);
        if (cc.D > best.D) best = cc;

        while (queue.Count > 0)
        {
            var cell = queue.Dequeue();
            if (cell.D > best.D) best = cell;
            if (cell.Max - best.D <= precision) continue;
            var h = cell.H / 2;
            Enqueue(new Cell(cell.X - h, cell.Y - h, h, rings)); Enqueue(new Cell(cell.X + h, cell.Y - h, h, rings));
            Enqueue(new Cell(cell.X - h, cell.Y + h, h, rings)); Enqueue(new Cell(cell.X + h, cell.Y + h, h, rings));
        }
        return (best.X / kx, best.Y);

        void Enqueue(Cell c) => queue.Enqueue(c, -c.Max);
    }

    private sealed class Cell
    {
        public double X, Y, H, D, Max;
        public Cell(double x, double y, double h, List<List<(double X, double Y)>> rings)
        { X = x; Y = y; H = h; D = SignedDistance(x, y, rings); Max = D + h * Math.Sqrt(2); }
    }

    private static double SignedDistance(double x, double y, List<List<(double X, double Y)>> rings)
    {
        var inside = false; var minDist2 = double.MaxValue;
        foreach (var ring in rings)
            for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
            {
                var a = ring[i]; var b = ring[j];
                if ((a.Y > y) != (b.Y > y) && x < (b.X - a.X) * (y - a.Y) / (b.Y - a.Y) + a.X) inside = !inside;
                var d = PointSegmentDistance((x, y), a, b);
                minDist2 = Math.Min(minDist2, d);
            }
        return inside ? minDist2 : -minDist2;
    }

    private static double RingArea(List<(double X, double Y)> r)
    {
        double s = 0;
        for (int i = 0, j = r.Count - 1; i < r.Count; j = i++) s += (r[j].X + r[i].X) * (r[j].Y - r[i].Y);
        return s / 2;
    }

    private static (double X, double Y) RingCentroid(List<(double X, double Y)> r)
    {
        double a = 0, cx = 0, cy = 0;
        for (int i = 0, j = r.Count - 1; i < r.Count; j = i++)
        {
            var f = r[i].X * r[j].Y - r[j].X * r[i].Y;
            a += f; cx += (r[i].X + r[j].X) * f; cy += (r[i].Y + r[j].Y) * f;
        }
        return a == 0 ? r[0] : (cx / (3 * a), cy / (3 * a));
    }
}
