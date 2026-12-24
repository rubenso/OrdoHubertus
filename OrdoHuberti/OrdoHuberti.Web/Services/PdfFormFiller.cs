using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using PdfSharp.Pdf.IO;

namespace OrdoHuberti.Web.Services;

/// <summary>
/// Vyplnění polí AcroForm v oficiálních tiskopisech. Pole se hledají podle názvu (hlavička) nebo podle polohy v tabulce,
/// protože názvy polí v tiskopisech Mysl jsou strojové (Text5.0.0 ...). Hodnoty se zapisují přímo do /V a prohlížeč
/// si vzhled polí vytvoří sám (NeedAppearances), takže funguje i česká diakritika.
/// </summary>
public sealed class PdfFormFiller : IDisposable
{
    private sealed record Widget(int Page, double Left, double Top, string Name, PdfDictionary Dict);

    private readonly PdfDocument _doc;
    private readonly List<Widget> _widgets = [];

    public PdfFormFiller(string path)
    {
        _doc = PdfReader.Open(path, PdfDocumentOpenMode.Modify);
        for (var p = 0; p < _doc.PageCount; p++)
        {
            if (_doc.Pages[p].Elements.GetObject("/Annots") is not PdfArray annots) continue;
            foreach (var item in annots)
            {
                var dict = (item as PdfReference)?.Value as PdfDictionary ?? item as PdfDictionary;
                if (dict is null || dict.Elements.GetName("/Subtype") != "/Widget") continue;
                if (dict.Elements.GetObject("/Rect") is not PdfArray rect || rect.Elements.Count < 4) continue;
                var x1 = Num(rect.Elements[0]);
                var x2 = Num(rect.Elements[2]);
                var y1 = Num(rect.Elements[1]);
                var y2 = Num(rect.Elements[3]);
                _widgets.Add(new Widget(p, Math.Min(x1, x2), Math.Max(y1, y2), FullName(dict), dict));
            }
        }
    }

    public int PageCount => _doc.PageCount;

    /// <summary>Vyplní pole podle plného názvu; vrací false, když pole v tiskopisu není.</summary>
    public bool SetByName(string name, string? value)
    {
        var w = _widgets.FirstOrDefault(x => x.Name == name);
        if (w is null) return false;
        Write(w, value);
        return true;
    }

    /// <summary>Vyplní pole, jehož levý okraj a horní hrana leží (s malou tolerancí) na dané poloze.</summary>
    public bool SetAt(int page, double left, double top, string? value)
    {
        var w = _widgets.FirstOrDefault(x => x.Page == page && Math.Abs(x.Left - left) <= 3 && Math.Abs(x.Top - top) <= 3);
        if (w is null) return false;
        Write(w, value);
        return true;
    }

    public byte[] Save()
    {
        _doc.AcroForm?.Elements.SetBoolean("/NeedAppearances", true);
        using var ms = new MemoryStream();
        _doc.Save(ms, false);
        return ms.ToArray();
    }

    public void Dispose() => _doc.Dispose();

    private static void Write(Widget w, string? value)
    {
        if (string.IsNullOrEmpty(value)) return;
        w.Dict.Elements["/V"] = new PdfString(value, PdfStringEncoding.Unicode);
        // Staré vzhledové proudy by prohlížeč jinak zobrazil místo nové hodnoty.
        w.Dict.Elements.Remove("/AP");
    }

    private static double Num(PdfItem item) => item switch
    {
        PdfReal r => r.Value,
        PdfInteger i => i.Value,
        PdfSharp.Pdf.Advanced.PdfReference { Value: PdfRealObject r } => r.Value,
        PdfSharp.Pdf.Advanced.PdfReference { Value: PdfIntegerObject i } => i.Value,
        _ => 0,
    };

    private static string FullName(PdfDictionary dict)
    {
        var parts = new List<string>();
        for (PdfDictionary? d = dict; d is not null; d = d.Elements.GetObject("/Parent") as PdfDictionary)
        {
            var t = d.Elements.GetString("/T");
            if (!string.IsNullOrEmpty(t)) parts.Add(t);
        }
        parts.Reverse();
        return string.Join('.', parts);
    }
}
