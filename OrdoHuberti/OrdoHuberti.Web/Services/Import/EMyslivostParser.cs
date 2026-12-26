using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace OrdoHuberti.Web.Services.Import;

public enum ImportFileKind { Unknown, Members, FeeHunters, Seals, Harvests, Ledger }

public static class ImportFileKindLabels
{
    public static string Cz(this ImportFileKind k) => k switch
    {
        ImportFileKind.Members => "Členové spolku",
        ImportFileKind.FeeHunters => "Poplatkoví lovci",
        ImportFileKind.Seals => "Plomby",
        ImportFileKind.Harvests => "Úlovky",
        ImportFileKind.Ledger => "Peněžní deník",
        _ => "Nerozpoznáno"
    };
}

public sealed record PersonRow(string Surname, string FirstName, string? Phone, string? Function)
{
    public string FullName => $"{FirstName} {Surname}".Trim();
}

public sealed record SealRow(string Number, string? State, DateTime? ChangedOn, string? Holder, DateOnly? HarvestDate,
    string? Species, string? Sex, string? AgeClass);

public sealed record HarvestRow(DateOnly Date, string Species, string? Sex, string? HuntType, string? SealNumber, string? Hunter,
    string? Use, decimal? Hvk, decimal? Fh, decimal? PricePerKg, decimal? Total);

public sealed record LedgerRow(DateOnly Date, string? Number, string? Type, string? Text, string? Category, string? CreatedBy, decimal Amount);

/// <summary>Obsah jednoho nahraného souboru z eMyslivosti po rozpoznání typu.</summary>
public sealed class ParsedFile
{
    public string FileName { get; init; } = "";
    public ImportFileKind Kind { get; set; }
    public string? GroundCode { get; set; }
    public DateOnly? ExportedOn { get; set; }
    public string? Error { get; set; }
    public List<string> Warnings { get; } = new();
    public List<PersonRow> People { get; } = new();
    public List<SealRow> Seals { get; } = new();
    public List<HarvestRow> Harvests { get; } = new();
    public List<LedgerRow> Ledger { get; } = new();
    public decimal? SummaryIncome { get; set; }
    public decimal? SummaryExpense { get; set; }

    public int RowCount => Kind switch
    {
        ImportFileKind.Members or ImportFileKind.FeeHunters => People.Count,
        ImportFileKind.Seals => Seals.Count,
        ImportFileKind.Harvests => Harvests.Count,
        ImportFileKind.Ledger => Ledger.Count,
        _ => 0
    };
}

/// <summary>Čte exporty .xlsx z eMyslivosti (členové, poplatkoví lovci, plomby, úlovky, peněžní deník) a rozpoznává je podle hlaviček.</summary>
public static class EMyslivostParser
{
    private const int HeaderSearchRows = 30;

    public static ParsedFile Parse(string fileName, Stream stream)
    {
        var file = new ParsedFile { FileName = fileName };
        List<object?[]> rows;
        try
        {
            rows = XlsxReader.ReadFirstSheet(stream);
        }
        catch (Exception ex) when (ex is InvalidDataException or System.Xml.XmlException or IOException or NotSupportedException)
        {
            file.Error = "Soubor nelze přečíst. Je potřeba sešit ve formátu .xlsx (starý formát .xls uložte jako .xlsx).";
            return file;
        }

        ReadMetadata(file, rows);
        var (kind, header) = Detect(rows);
        file.Kind = kind;
        if (kind == ImportFileKind.Unknown)
        {
            file.Error = "Typ souboru se nepodařilo rozpoznat podle hlavičky tabulky.";
            return file;
        }

        var cols = Columns(rows[header]);
        var data = rows.Skip(header + 1).Where(r => r.Any(c => !IsBlank(c))).ToList();
        switch (kind)
        {
            case ImportFileKind.Members:
            case ImportFileKind.FeeHunters: ReadPeople(file, cols, data); break;
            case ImportFileKind.Seals: ReadSeals(file, cols, data); break;
            case ImportFileKind.Harvests: ReadHarvests(file, cols, data); break;
            case ImportFileKind.Ledger: ReadLedger(file, rows[header], cols, data); break;
        }
        return file;
    }

    private static void ReadMetadata(ParsedFile file, List<object?[]> rows)
    {
        foreach (var row in rows.Take(HeaderSearchRows))
        for (var i = 0; i < row.Length; i++)
        {
            if (row[i] is not string s) continue;
            if (file.GroundCode is null && Regex.Match(s, @"\bCZ\d{6,}\b") is { Success: true } m) file.GroundCode = m.Value;
            if (file.ExportedOn is null && Norm(s).StartsWith("datum exportu"))
            {
                // datum je buď ve stejné buňce („Datum exportu: 26.12.2026“), nebo v buňce vedle
                var text = s + " " + (i + 1 < row.Length ? Str(row[i + 1]) : null);
                if (Regex.Match(text, @"\d{1,2}\.\s*\d{1,2}\.\s*\d{4}") is { Success: true } d && TryDate(d.Value, out var date))
                    file.ExportedOn = date;
            }
        }

        // souhrn peněžního deníku: dvojice „Přijem | 100,00 Kč“ a „Výdej | 0,00 Kč“
        foreach (var row in rows.Take(HeaderSearchRows))
        {
            if (row.Length < 2 || row[0] is not string label) continue;
            var n = Norm(label);
            if (n is "prijem" or "prijmy") file.SummaryIncome = ToDecimal(row[1]);
            else if (n is "vydej" or "vydaje") file.SummaryExpense = ToDecimal(row[1]);
        }
    }

    private static (ImportFileKind, int) Detect(List<object?[]> rows)
    {
        var title = "";
        for (var i = 0; i < Math.Min(rows.Count, HeaderSearchRows); i++)
        {
            var cells = rows[i].Select(c => c is string s ? Norm(s) : "").Where(s => s.Length > 0).ToList();
            if (cells.Count == 0) continue;
            bool Has(string x) => cells.Contains(x);

            if (Has("seal number") || Has("drzitel plomby")) return (ImportFileKind.Seals, i);
            if (Has("datum ulovku") && Has("druh zvere")) return (ImportFileKind.Harvests, i);
            if (Has("datum") && Has("cislo") && Has("typ") && Has("text") && Has("castka")) return (ImportFileKind.Ledger, i);
            if (Has("prijmeni") && Has("jmeno"))
            {
                if (title.Contains("poplatkov")) return (ImportFileKind.FeeHunters, i);
                if (Has("funkce v ms") || title.Contains("clen")) return (ImportFileKind.Members, i);
                return (ImportFileKind.FeeHunters, i);
            }
            title += " " + string.Join(' ', cells);
        }
        return (ImportFileKind.Unknown, -1);
    }

    private static Dictionary<string, int> Columns(object?[] header)
    {
        var map = new Dictionary<string, int>();
        for (var i = 0; i < header.Length; i++)
            if (header[i] is string s && Norm(s) is { Length: > 0 } n) map.TryAdd(n, i);
        return map;
    }

    private static object? At(object?[] row, Dictionary<string, int> cols, string key, bool startsWith = false)
    {
        if (cols.TryGetValue(key, out var i)) return i < row.Length ? row[i] : null;
        if (!startsWith) return null;
        foreach (var (k, idx) in cols)
            if (k.StartsWith(key, StringComparison.Ordinal)) return idx < row.Length ? row[idx] : null;
        return null;
    }

    private static void ReadPeople(ParsedFile file, Dictionary<string, int> cols, List<object?[]> data)
    {
        foreach (var r in data)
        {
            var surname = Str(At(r, cols, "prijmeni"));
            var first = Str(At(r, cols, "jmeno"));
            if (surname is null && first is null) continue;
            file.People.Add(new PersonRow(surname ?? "", first ?? "", Str(At(r, cols, "telefon")), Str(At(r, cols, "funkce v ms"))));
        }
    }

    private static void ReadSeals(ParsedFile file, Dictionary<string, int> cols, List<object?[]> data)
    {
        foreach (var r in data)
        {
            var number = Str(At(r, cols, "seal number"));
            if (number is null) { file.Warnings.Add("Řádek bez čísla plomby byl vynechán."); continue; }
            file.Seals.Add(new SealRow(number, Str(At(r, cols, "stav")), ToDateTime(At(r, cols, "posledni zmena stavu")),
                Str(At(r, cols, "drzitel plomby")), ToDate(At(r, cols, "datum ulovku")), Str(At(r, cols, "druh zvere")),
                Str(At(r, cols, "pohlavi")), Str(At(r, cols, "vekova trida"))));
        }
    }

    private static void ReadHarvests(ParsedFile file, Dictionary<string, int> cols, List<object?[]> data)
    {
        var n = 0;
        foreach (var r in data)
        {
            n++;
            var date = ToDate(At(r, cols, "datum ulovku"));
            var species = Str(At(r, cols, "druh zvere"));
            if (date is null || species is null) { file.Warnings.Add($"Úlovek na řádku {n} nemá datum nebo druh zvěře a byl vynechán."); continue; }
            file.Harvests.Add(new HarvestRow(date.Value, species, Str(At(r, cols, "pohlavi")), Str(At(r, cols, "druh lovu")),
                Str(At(r, cols, "cislo plomby")), Str(At(r, cols, "lovec")), Str(At(r, cols, "vyuziti uloveneho kusu")),
                ToDecimal(At(r, cols, "hmotnost vyvrzeneho kusu", true)), ToDecimal(At(r, cols, "fakturovana hmotnost", true)),
                ToDecimal(At(r, cols, "cena / 1kg", true)), ToDecimal(At(r, cols, "cena celkem", true))));
        }
    }

    private static void ReadLedger(ParsedFile file, object?[] header, Dictionary<string, int> cols, List<object?[]> data)
    {
        cols.TryGetValue("text", out var textCol);
        cols.TryGetValue("vytvoril", out var byCol);
        // sloupce mezi „text“ a „vytvořil“ jsou kategorie příjmů a výdajů; vyplněná buňka znamená příslušnost ke kategorii
        var categoryCols = byCol > textCol + 1
            ? Enumerable.Range(textCol + 1, byCol - textCol - 1).Where(i => i < header.Length && header[i] is string).ToList()
            : new List<int>();

        var n = 0;
        foreach (var r in data)
        {
            n++;
            var date = ToDate(At(r, cols, "datum"));
            var amount = ToDecimal(At(r, cols, "castka"));
            if (date is null || amount is null) { file.Warnings.Add($"Záznam deníku na řádku {n} nemá datum nebo částku a byl vynechán."); continue; }
            var category = categoryCols.Where(i => i < r.Length && !IsBlank(r[i])).Select(i => Str(header[i])).FirstOrDefault();
            file.Ledger.Add(new LedgerRow(date.Value, Str(At(r, cols, "cislo")), Str(At(r, cols, "typ")), Str(At(r, cols, "text")),
                category, Str(At(r, cols, "vytvoril")), amount.Value));
        }
    }

    // --- pomocné funkce ---

    /// <summary>Bez diakritiky, malá písmena, sjednocené mezery.</summary>
    public static string Norm(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return "";
        var d = s.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(d.Length);
        foreach (var ch in d)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(char.IsWhiteSpace(ch) || ch == '\u00A0' ? ' ' : char.ToLowerInvariant(ch));
        }
        return Regex.Replace(sb.ToString(), @"\s+", " ").Trim().TrimEnd(':');
    }

    private static bool IsBlank(object? c) => c is null || (c is string s && string.IsNullOrWhiteSpace(s));

    public static string? Str(object? c)
    {
        var s = c switch
        {
            null => null,
            string t => t,
            DateTime d => d.ToString("d. M. yyyy", CultureInfo.InvariantCulture),
            double n => n.ToString("0.##", CultureInfo.InvariantCulture),
            _ => c.ToString()
        };
        s = s?.Replace('\u00A0', ' ').Trim();
        return string.IsNullOrEmpty(s) ? null : s;
    }

    private static bool TryDate(string s, out DateOnly date)
    {
        var ok = DateTime.TryParseExact(Regex.Replace(s.Trim(), @"\s+", ""), new[] { "d.M.yyyy", "dd.MM.yyyy", "d.M.yyyyHH:mm", "d.M.yyyyH:mm:ss", "yyyy-MM-dd" },
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt);
        date = DateOnly.FromDateTime(dt);
        return ok;
    }

    private static DateOnly? ToDate(object? c) => ToDateTime(c) is { } d ? DateOnly.FromDateTime(d) : null;

    private static DateTime? ToDateTime(object? c)
    {
        switch (c)
        {
            case DateTime d: return d;
            case string s when TryDate(s, out var d): return d.ToDateTime(TimeOnly.MinValue);
            case string s when DateTime.TryParse(s.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var d): return d;
            default: return null;
        }
    }

    /// <summary>Částka z textu typu „1 250,50 Kč“ nebo „-100,00 Kč“, případně z čísla.</summary>
    public static decimal? ToDecimal(object? c)
    {
        switch (c)
        {
            case double d: return (decimal)d;
            case string s:
                var t = Regex.Replace(s.Replace('\u2212', '-'), @"[^\d,.\-]", "");
                if (t.Length == 0) return null;
                if (t.Contains(',')) t = t.Replace(".", "").Replace(',', '.');
                return decimal.TryParse(t, NumberStyles.Number | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var v) ? v : null;
            default: return null;
        }
    }
}
