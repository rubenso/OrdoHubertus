using System.Security.Cryptography;
using System.Text;
using OrdoHuberti.Shared.Models;

namespace OrdoHuberti.Data;

/// <summary>
/// Výchozí seznam zvěře s dobami lovu podle Zákona o myslivosti (§ 1, § 2a, § 3) pro spolek, který ho ještě nemá.
/// Spárkatá zvěř se člení na pohlaví a věkové třídy. Drobná zvěř (srstnatá i pernatá) a zvěř myslivosti škodící mají jeden řádek pro oba pohlaví,
/// pokud mají stejnou dobu lovu; jinak samostatné řádky.
/// </summary>
internal static class GameSeasonCatalog
{
    private const string Sparkata = GameGroups.Sparkata;
    private const string Drobna = GameGroups.Drobna;
    private const string Skodici = GameGroups.Skodici;
    private const string Vsechny = "všechny";

    private const string ZverDo2 = "zvěř do 2 let věku";
    private const string AgeClasses = "I., II., III. věková třída";

    private const string Odchylna = "Odchylná doba lovu dle § 2a (do 31. 3. 2030)";
    private const string OdchylnaObora = Odchylna + "; v oboře celoročně";
    private const string Prvni = "Dle § 1";
    private const string Regulace = "Celoroční regulace dle vyhlášky č. 454/2021 Sb.";
    private const string Selmovy = "Do konce února; v oblastech chovu tetřeva, tetřívka, jeřábka a koroptve celoročně";
    private const string Bazantnice = "Pouze v bažantnici a samostatné bažantnici (mimo ni hájena)";

    private sealed record Season(int FromMonth, int FromDay, int ToMonth, int ToDay, string? Note);
    private sealed record Row(string Category, string Species, string AgeSex, Season Season);

    private static Season S(int fromMonth, int fromDay, int toMonth, int toDay, string? note) => new(fromMonth, fromDay, toMonth, toDay, note);

    private static readonly Row[] Rows = Build();

    private static Row[] Build()
    {
        var rows = new List<Row>();

        // Samec se všemi věkovými třídami na jednom řádku, samice a zvěř do 2 let věku.
        void Hoofed(string species, string male, string female, Season m, Season f, Season young)
        {
            rows.Add(new(Sparkata, species, $"{male}, {AgeClasses}", m));
            rows.Add(new(Sparkata, species, female, f));
            rows.Add(new(Sparkata, species, ZverDo2, young));
        }

        // Stejná doba lovu pro oba pohlaví: jeden řádek.
        void Both(string category, string species, Season s) => rows.Add(new(category, species, Vsechny, s));

        void SexesDiff(string category, string species, string male, Season m, string female, Season f)
        {
            rows.Add(new(category, species, male, m));
            rows.Add(new(category, species, female, f));
        }

        var young = S(1, 1, 12, 31, Odchylna);
        var stagM = S(7, 1, 1, 31, OdchylnaObora);
        var stagF = S(8, 1, 1, 31, OdchylnaObora);

        rows.Add(new(Sparkata, "Prase divoké", "samec", S(1, 1, 12, 31, "Celoročně dle § 1")));
        rows.Add(new(Sparkata, "Prase divoké", "samice", S(1, 1, 12, 31, "Celoročně dle § 1")));
        rows.Add(new(Sparkata, "Prase divoké", ZverDo2, S(1, 1, 12, 31, "Celoročně dle § 1")));
        Hoofed("Jelen evropský", "jelen", "laň", stagM, stagF, young);
        Hoofed("Daněk skvrnitý", "daněk", "daněla", stagM, stagF, young);
        Hoofed("Sika japonský", "jelen", "laň", stagM, stagF, young);
        Hoofed("Sika Dybowského", "jelen", "laň", stagM, stagF, young);
        Hoofed("Muflon", "muflon", "muflonka", S(7, 1, 3, 31, OdchylnaObora), S(7, 1, 12, 31, OdchylnaObora), young);
        Hoofed("Srnec obecný", "srnec", "srna", S(5, 1, 9, 30, "Dle § 1 i § 2a; v oboře celoročně"), S(8, 1, 12, 31, OdchylnaObora), young);
        Hoofed("Kamzík horský", "kamzík", "kamzice", S(10, 1, 12, 31, OdchylnaObora), S(10, 1, 12, 31, OdchylnaObora), young);
        Hoofed("Jelenec běloocasý", "jelen", "laň", S(9, 1, 12, 31, "Dle § 1; v oboře celoročně"), S(9, 1, 12, 31, "Dle § 1; v oboře celoročně"), S(9, 1, 12, 31, "Kolouch; dle § 1, v oboře celoročně"));
        Hoofed("Koza bezoárová", "kozel", "koza", S(9, 1, 12, 31, "Dle § 1; v oboře celoročně"), S(9, 1, 12, 31, "Dle § 1; v oboře celoročně"), S(9, 1, 12, 31, "Kuzle; dle § 1, v oboře celoročně"));

        Both(Drobna, "Zajíc polní", S(11, 1, 12, 31, "S dravcem 1. 9.–31. 12., odchytem 1. 1.–31. 1., v oplocených vinicích celoročně"));
        Both(Drobna, "Králík divoký", S(9, 1, 12, 31, "V oplocených vinicích celoročně (vyhláška č. 64/2025 Sb.)"));
        Both(Drobna, "Ondatra pižmová", S(11, 1, 2, 28, "Do konce února (v přestupném roce 29. 2.)"));

        Both(Skodici, "Liška obecná", S(7, 1, 2, 28, Selmovy));
        Both(Skodici, "Kuna lesní", S(11, 1, 2, 28, Selmovy));
        Both(Skodici, "Kuna skalní", S(11, 1, 2, 28, Selmovy));
        Both(Skodici, "Jezevec lesní", S(9, 1, 11, 30, "V oblastech chovu tetřeva, tetřívka, jeřábka a koroptve celoročně"));

        SexesDiff(Drobna, "Bažant obecný", "kohout", S(10, 16, 1, 31, "V bažantnici celoročně; s dravcem 1. 9.–31. 1., odchytem 1. 1.–31. 3."), "slepice", S(1, 1, 12, 31, Bazantnice));
        SexesDiff(Drobna, "Bažant královský", "kohout", S(10, 16, 3, 15, "V bažantnici kohout i slepice celoročně"), "slepice", S(1, 1, 12, 31, Bazantnice));
        Both(Drobna, "Orebice rudá", S(9, 1, 2, 28, "Do konce února; v bažantnici (i s dravcem) celoročně"));
        Both(Drobna, "Krocan divoký", S(10, 1, 12, 31, "Krocan navíc 15. 3.–15. 4.; v bažantnici celoročně"));
        Both(Drobna, "Perlička obecná", S(10, 16, 12, 31, "V bažantnici celoročně"));
        Both(Drobna, "Kachna divoká", S(9, 1, 11, 30, Prvni));
        Both(Drobna, "Husa polní", S(8, 16, 1, 15, "Pouze na společných lovech (dle § 3)"));
        Both(Drobna, "Husa velká", S(8, 16, 1, 15, "Pouze na společných lovech (dle § 3)"));
        Both(Drobna, "Husa běločelá", S(8, 16, 1, 15, "Pouze na společných lovech (dle § 3)"));
        Both(Drobna, "Holub hřivnáč", S(8, 1, 10, 31, Prvni));
        Both(Drobna, "Hrdlička zahradní", S(10, 16, 2, 15, Prvni));
        Both(Drobna, "Straka obecná", S(7, 1, 2, 28, "Do konce února"));
        Both(Drobna, "Vrána obecná", S(7, 1, 2, 28, "Do konce února"));

        Both(Skodici, "Mýval severní", S(1, 1, 12, 31, Regulace));
        Both(Skodici, "Psík mývalovitý", S(1, 1, 12, 31, Regulace));
        Both(Skodici, "Norek americký", S(1, 1, 12, 31, Regulace));
        Both(Skodici, "Nutrie říční", S(1, 1, 12, 31, Regulace));
        Both(Skodici, "Husice nilská", S(1, 1, 12, 31, Regulace));

        return [.. rows];
    }

    /// <summary>Řádky seznamu zvěře. Pro ilustraci je část druhů rovnou zařazena do Normovaná / Nenormovaná (hospodář to může změnit).</summary>
    public static IEnumerable<GameSeason> Create(Guid tenantId) =>
        Rows.Select(r =>
        {
            var s = new GameSeason
            {
                    Id = IdFor(tenantId, r.Species, r.AgeSex),
                    TenantId = tenantId,
                    Category = r.Category,
                    SpeciesName = r.Species,
                    AgeSexCategory = r.AgeSex,
                    FromMonth = r.Season.FromMonth,
                    FromDay = r.Season.FromDay,
                    ToMonth = r.Season.ToMonth,
                    ToDay = r.Season.ToDay,
                    Note = r.Season.Note,
                    IsNormovana = IsIllustrativeNormovana(r.Species),
                    IsNenormovana = IsIllustrativeNenormovana(r.Category, r.Species),
                };
                if (s.IsNormovana || s.IsNenormovana) s.CopySeasonToHunt();
                return s;
            });

    private static readonly HashSet<string> IllustrativeNormovana = ["Prase divoké", "Srnec obecný", "Daněk skvrnitý"];

    private static bool IsIllustrativeNormovana(string species) => IllustrativeNormovana.Contains(species);

    // Nenormovaná: liška a veškerá zvěř myslivosti škodící.
    private static bool IsIllustrativeNenormovana(string category, string species) => category == Skodici || species == "Liška obecná";

    /// <summary>Zařadí ilustrační zvěř do Normovaná / Nenormovaná spolku, který zatím nemá zařazenu žádnou. Další změny hospodáře se nepřepisují, dokud nějaká zvěř zařazena zůstane.</summary>
    public static void ApplyIllustrativeSelection(IEnumerable<GameSeason> seasons)
    {
        var list = seasons.ToList();
        if (list.Any(s => s.IsNormovana || s.IsNenormovana)) return;
        foreach (var s in list)
        {
            s.IsNormovana = IsIllustrativeNormovana(s.SpeciesName);
            s.IsNenormovana = IsIllustrativeNenormovana(s.Category, s.SpeciesName);
            if (s.IsNormovana || s.IsNenormovana) s.CopySeasonToHunt();
        }
    }

    /// <summary>
    /// TESTOVACÍ doplnění: zařadí do Normovaná daňka, prase divoké a srnce a do Nenormovaná lišku, zvěř škodící, husy a kachnu divokou
    /// (pro každý spolek, i když už něco zařazeno má). Jen přidává; po restartu se zařazení znovu doplní.
    /// </summary>
    public static void ApplyTestSelection(IEnumerable<GameSeason> seasons)
    {
        foreach (var s in seasons)
        {
            var normovana = IllustrativeNormovana.Contains(s.SpeciesName);
            var nenormovana = IsIllustrativeNenormovana(s.Category, s.SpeciesName)
                || s.SpeciesName.StartsWith("Husa ", StringComparison.OrdinalIgnoreCase)
                || s.SpeciesName.Equals("Kachna divoká", StringComparison.OrdinalIgnoreCase);

            var changed = false;
            if (normovana && !s.IsNormovana) { s.IsNormovana = true; changed = true; }
            if (nenormovana && !s.IsNenormovana) { s.IsNenormovana = true; changed = true; }
            if (changed && !s.HasHuntSeason) s.CopySeasonToHunt();
        }
    }

    /// <summary>Id řádku výchozího seznamu; odvozené z druhu a kategorie, aby opakovaný zápis nevytvořil duplicity.</summary>
    public static Guid IdFor(Guid tenantId, string species, string ageSex)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"{tenantId:N}|GameSeason|{species}|{ageSex}"));
        return new Guid(bytes.AsSpan(0, 16));
    }
}
