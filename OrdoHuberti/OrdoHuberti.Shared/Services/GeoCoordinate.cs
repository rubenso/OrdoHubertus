using System.Globalization;
using System.Text.RegularExpressions;

namespace OrdoHuberti.Shared.Services;

/// <summary>Načte GPS souřadnice zapsané ručně: 49.2363, 14.8054 · 49.2363N 14.8054E · 49°14'10.7"N 14°48'19.4"E · 49°14.178'N, 14°48.324'E.</summary>
public static partial class GeoCoordinate
{
    // Minuty a vteřiny se berou jen s jejich značkou (' a "), aby se desetinná čárka "49,2 14,8" nepletla s minutami.
    [GeneratedRegex(
        """(?:(?<h1>[NSEW])\s*)?(?<sign>[-+])?\s*(?<d>\d+(?:[.,]\d+)?)\s*°?\s*(?:(?<m>\d+(?:[.,]\d+)?)\s*'\s*)?(?:(?<s>\d+(?:[.,]\d+)?)\s*"\s*)?(?(h1)|(?<h2>[NSEW])?)""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ComponentRegex();

    public static bool TryParse(string? text, out double latitude, out double longitude)
    {
        latitude = longitude = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;

        var s = text.Trim()
            .Replace('\u00BA', '°').Replace('\u02DA', '°')
            .Replace('\u2032', '\'').Replace('\u2019', '\'').Replace('\u2018', '\'')
            .Replace('\u2033', '"').Replace('\u201D', '"').Replace('\u201C', '"')
            .Replace("''", "\"");

        var matches = ComponentRegex().Matches(s);
        if (matches.Count != 2) return false;

        var values = new double[2];
        var axis = new char[2]; // 'N' = šířka, 'E' = délka, ' ' = neuvedeno
        for (var i = 0; i < 2; i++)
        {
            var m = matches[i];
            if (!TryNumber(m.Groups["d"].Value, out var deg)) return false;
            double min = 0, sec = 0;
            if (m.Groups["m"].Success && (!TryNumber(m.Groups["m"].Value, out min) || min >= 60)) return false;
            if (m.Groups["s"].Success && (!TryNumber(m.Groups["s"].Value, out sec) || sec >= 60)) return false;

            var value = deg + min / 60 + sec / 3600;
            var hemisphere = (m.Groups["h1"].Success ? m.Groups["h1"].Value : m.Groups["h2"].Value).ToUpperInvariant();
            if (m.Groups["sign"].Value == "-") value = -value;
            if (hemisphere is "S" or "W") value = -Math.Abs(value);

            values[i] = value;
            axis[i] = hemisphere switch { "N" or "S" => 'N', "E" or "W" => 'E', _ => ' ' };
        }

        double lat, lon;
        if (axis[0] == ' ' && axis[1] == ' ') (lat, lon) = (values[0], values[1]);
        else if (axis[0] == 'N' && axis[1] != 'N') (lat, lon) = (values[0], values[1]);
        else if (axis[0] == 'E' && axis[1] != 'E') (lat, lon) = (values[1], values[0]);
        else if (axis[0] == ' ' && axis[1] == 'E') (lat, lon) = (values[0], values[1]);
        else if (axis[0] == ' ' && axis[1] == 'N') (lat, lon) = (values[1], values[0]);
        else return false;

        if (lat is < -90 or > 90 || lon is < -180 or > 180) return false;
        latitude = lat;
        longitude = lon;
        return true;
    }

    private static bool TryNumber(string text, out double value) =>
        double.TryParse(text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value);

    /// <summary>Souřadnice jako text s tečkou (např. pro odkazy na mapy).</summary>
    public static string Format(double value) => value.ToString("0.000000", CultureInfo.InvariantCulture);

    /// <summary>Odkaz, který v mapové aplikaci zahájí navigaci k bodu.</summary>
    public static string NavigationUrl(double latitude, double longitude) =>
        $"https://www.google.com/maps/dir/?api=1&destination={Format(latitude)},{Format(longitude)}";
}
