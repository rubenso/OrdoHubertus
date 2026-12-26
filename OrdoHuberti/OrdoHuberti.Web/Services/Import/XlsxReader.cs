using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace OrdoHuberti.Web.Services.Import;

/// <summary>Minimální čtečka sešitů .xlsx (první list): texty, čísla a data. Nepotřebuje externí knihovnu.</summary>
internal static class XlsxReader
{
    private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace Rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace PkgRel = "http://schemas.openxmlformats.org/package/2006/relationships";

    private const long MaxEntryBytes = 64 * 1024 * 1024;
    private const int MaxRows = 200_000;

    /// <summary>Řádky prvního listu; buňka je string, double, DateTime, bool nebo null.</summary>
    public static List<object?[]> ReadFirstSheet(Stream stream)
    {
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        var shared = ReadSharedStrings(zip);
        var dateStyles = ReadDateStyles(zip);
        var sheet = Load(zip, FindFirstSheetPath(zip)) ?? throw new InvalidDataException("Sešit neobsahuje žádný list.");

        var rows = new List<object?[]>();
        foreach (var row in sheet.Descendants(Main + "row"))
        {
            var index = int.TryParse((string?)row.Attribute("r"), out var r) ? r - 1 : rows.Count;
            if (index is < 0 or >= MaxRows) throw new InvalidDataException("Neplatné číslo řádku.");
            while (rows.Count <= index) rows.Add(Array.Empty<object?>());

            var cells = new List<object?>();
            var next = 0;
            foreach (var c in row.Elements(Main + "c"))
            {
                var col = ColumnIndex((string?)c.Attribute("r")) ?? next;
                if (col > 500) continue;
                while (cells.Count <= col) cells.Add(null);
                cells[col] = CellValue(c, shared, dateStyles);
                next = col + 1;
            }
            rows[index] = cells.ToArray();
        }
        return rows;
    }

    private static object? CellValue(XElement c, List<string> shared, bool[] dateStyles)
    {
        var type = (string?)c.Attribute("t");
        if (type == "inlineStr")
            return string.Concat(c.Element(Main + "is")?.Descendants(Main + "t").Select(t => t.Value) ?? Enumerable.Empty<string>());

        var v = (string?)c.Element(Main + "v");
        if (v is null) return null;
        switch (type)
        {
            case "s": return int.TryParse(v, out var i) && i >= 0 && i < shared.Count ? shared[i] : null;
            case "str": return v;
            case "b": return v == "1";
            case "e": return null;
            case "d": return DateTime.TryParse(v, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : v;
        }

        if (!double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)) return v;
        var style = int.TryParse((string?)c.Attribute("s"), out var s) ? s : 0;
        if (style < dateStyles.Length && dateStyles[style])
        {
            try { return DateTime.FromOADate(number); }
            catch (ArgumentException) { return number; }
        }
        return number;
    }

    private static int? ColumnIndex(string? reference)
    {
        if (string.IsNullOrEmpty(reference)) return null;
        var n = 0;
        var letters = 0;
        foreach (var ch in reference)
        {
            if (!char.IsAsciiLetter(ch)) break;
            n = n * 26 + (char.ToUpperInvariant(ch) - 'A' + 1);
            letters++;
        }
        return letters == 0 ? null : n - 1;
    }

    private static List<string> ReadSharedStrings(ZipArchive zip)
    {
        var result = new List<string>();
        if (Load(zip, "xl/sharedStrings.xml") is not { } doc) return result;
        foreach (var si in doc.Descendants(Main + "si"))
            result.Add(string.Concat(si.Descendants(Main + "t").Where(t => t.Parent?.Name != Main + "rPh").Select(t => t.Value)));
        return result;
    }

    private static bool[] ReadDateStyles(ZipArchive zip)
    {
        if (Load(zip, "xl/styles.xml") is not { } doc) return Array.Empty<bool>();
        var custom = new Dictionary<int, string>();
        foreach (var f in doc.Descendants(Main + "numFmt"))
            if (int.TryParse((string?)f.Attribute("numFmtId"), out var id)) custom[id] = (string?)f.Attribute("formatCode") ?? "";

        var xfs = doc.Descendants(Main + "cellXfs").FirstOrDefault()?.Elements(Main + "xf");
        if (xfs is null) return Array.Empty<bool>();
        return xfs.Select(xf => int.TryParse((string?)xf.Attribute("numFmtId"), out var id) && IsDateFormat(id, custom)).ToArray();
    }

    private static bool IsDateFormat(int id, Dictionary<int, string> custom)
    {
        if (id is >= 14 and <= 22 or >= 27 and <= 36 or >= 45 and <= 47 or >= 50 and <= 58) return true;
        if (!custom.TryGetValue(id, out var code)) return false;
        var stripped = Regex.Replace(code, "\"[^\"]*\"|\\[[^\\]]*\\]|\\\\.", "");
        return Regex.IsMatch(stripped, "[dmyhs]", RegexOptions.IgnoreCase);
    }

    private static string FindFirstSheetPath(ZipArchive zip)
    {
        var rid = Load(zip, "xl/workbook.xml")?.Descendants(Main + "sheet").FirstOrDefault()?.Attribute(Rel + "id")?.Value;
        var target = Load(zip, "xl/_rels/workbook.xml.rels")?.Descendants(PkgRel + "Relationship")
            .FirstOrDefault(r => (string?)r.Attribute("Id") == rid)?.Attribute("Target")?.Value;
        if (string.IsNullOrEmpty(target)) return "xl/worksheets/sheet1.xml";
        return target.StartsWith('/') ? target.TrimStart('/') : "xl/" + target;
    }

    private static XDocument? Load(ZipArchive zip, string path)
    {
        var entry = zip.Entries.FirstOrDefault(e => string.Equals(e.FullName, path, StringComparison.OrdinalIgnoreCase));
        if (entry is null) return null;
        if (entry.Length > MaxEntryBytes) throw new InvalidDataException("Soubor je příliš velký.");
        using var s = entry.Open();
        using var reader = XmlReader.Create(s, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        return XDocument.Load(reader);
    }
}
