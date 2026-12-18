using System.Security.Cryptography;
using System.Text;
using OrdoHuberti.Shared.Models;

namespace OrdoHuberti.Data;

/// <summary>
/// Výchozí seznam zvěře s dobami lovu podle Zákona o myslivosti (§ 1, § 2a, § 3) pro spolek, který ho ještě nemá.
/// Spárkatá zvěř se člení na pohlaví a věkové třídy, ostatní zvěř (drobná, pernatá, šelmy, nepůvodní) jen na pohlaví.
/// </summary>
internal static class GameSeasonCatalog
{
    private const string Sparkata = "Spárkatá zvěř";
    private const string Drobna = "Drobná zvěř srstnatá";
    private const string Selmy = "Šelmy";
    private const string Pernata = "Pernatá zvěř";
    private const string Nepuvodni = "Nepůvodní a invazní druhy";

    private const string ZverDo2 = "zvěř do 2 let věku";
    private static readonly string[] AgeClasses = ["I. věková třída", "II. věková třída", "III. věková třída"];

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

        // Samec ve třech věkových třídách, samice a zvěř do 2 let věku.
        void Hoofed(string species, string male, string female, Season m, Season f, Season young)
        {
            foreach (var age in AgeClasses) rows.Add(new(Sparkata, species, $"{male}, {age}", m));
            rows.Add(new(Sparkata, species, female, f));
            rows.Add(new(Sparkata, species, ZverDo2, young));
        }

        // Ostatní zvěř se při návrhu lovu rozlišuje jen podle pohlaví.
        void Sexes(string category, string species, Season s, string male = "samec", string female = "samice")
        {
            rows.Add(new(category, species, male, s));
            rows.Add(new(category, species, female, s));
        }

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

        Sexes(Drobna, "Zajíc polní", S(11, 1, 12, 31, "S dravcem 1. 9.–31. 12., odchytem 1. 1.–31. 1., v oplocených vinicích celoročně"));
        Sexes(Drobna, "Králík divoký", S(9, 1, 12, 31, "V oplocených vinicích celoročně (vyhláška č. 64/2025 Sb.)"));
        Sexes(Drobna, "Ondatra pižmová", S(11, 1, 2, 28, "Do konce února (v přestupném roce 29. 2.)"));

        Sexes(Selmy, "Liška obecná", S(7, 1, 2, 28, Selmovy));
        Sexes(Selmy, "Kuna lesní", S(11, 1, 2, 28, Selmovy));
        Sexes(Selmy, "Kuna skalní", S(11, 1, 2, 28, Selmovy));
        Sexes(Selmy, "Jezevec lesní", S(9, 1, 11, 30, "V oblastech chovu tetřeva, tetřívka, jeřábka a koroptve celoročně"));

        SexesDiff(Pernata, "Bažant obecný", "kohout", S(10, 16, 1, 31, "V bažantnici celoročně; s dravcem 1. 9.–31. 1., odchytem 1. 1.–31. 3."), "slepice", S(1, 1, 12, 31, Bazantnice));
        SexesDiff(Pernata, "Bažant královský", "kohout", S(10, 16, 3, 15, "V bažantnici kohout i slepice celoročně"), "slepice", S(1, 1, 12, 31, Bazantnice));
        Sexes(Pernata, "Orebice rudá", S(9, 1, 2, 28, "Do konce února; v bažantnici (i s dravcem) celoročně"), "kohout", "slepice");
        Sexes(Pernata, "Krocan divoký", S(10, 1, 12, 31, "Krocan navíc 15. 3.–15. 4.; v bažantnici celoročně"), "krocan", "krůta");
        Sexes(Pernata, "Perlička obecná", S(10, 16, 12, 31, "V bažantnici celoročně"));
        Sexes(Pernata, "Kachna divoká", S(9, 1, 11, 30, Prvni), "kačer", "kachna");
        Sexes(Pernata, "Husa polní", S(8, 16, 1, 15, "Pouze na společných lovech (dle § 3)"));
        Sexes(Pernata, "Husa velká", S(8, 16, 1, 15, "Pouze na společných lovech (dle § 3)"));
        Sexes(Pernata, "Husa běločelá", S(8, 16, 1, 15, "Pouze na společných lovech (dle § 3)"));
        Sexes(Pernata, "Holub hřivnáč", S(8, 1, 10, 31, Prvni));
        Sexes(Pernata, "Hrdlička zahradní", S(10, 16, 2, 15, Prvni));
        Sexes(Pernata, "Straka obecná", S(7, 1, 2, 28, "Do konce února"));
        Sexes(Pernata, "Vrána obecná", S(7, 1, 2, 28, "Do konce února"));

        Sexes(Nepuvodni, "Mýval severní", S(1, 1, 12, 31, Regulace));
        Sexes(Nepuvodni, "Psík mývalovitý", S(1, 1, 12, 31, Regulace));
        Sexes(Nepuvodni, "Norek americký", S(1, 1, 12, 31, Regulace));
        Sexes(Nepuvodni, "Nutrie říční", S(1, 1, 12, 31, Regulace));
        Sexes(Nepuvodni, "Husice nilská", S(1, 1, 12, 31, Regulace));

        return [.. rows];
    }

    /// <summary>Řádky seznamu zvěře. U ukázkového spolku jsou některé druhy rovnou zařazeny do Normovaná / Nenormovaná.</summary>
    public static IEnumerable<GameSeason> Create(Guid tenantId, bool demoSelection = false) =>
        Rows.Select(r => new GameSeason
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
            IsNormovana = demoSelection && DemoNormovana.Contains(r.Species),
            IsNenormovana = demoSelection && DemoNenormovana.Contains(r.Species),
        });

    private static readonly HashSet<string> DemoNormovana = ["Srnec obecný", "Jelen evropský", "Prase divoké"];
    private static readonly HashSet<string> DemoNenormovana = ["Liška obecná", "Zajíc polní", "Bažant obecný"];

    /// <summary>Id řádku výchozího seznamu; odvozené z druhu a kategorie, aby opakovaný zápis nevytvořil duplicity.</summary>
    public static Guid IdFor(Guid tenantId, string species, string ageSex)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"{tenantId:N}|GameSeason|{species}|{ageSex}"));
        return new Guid(bytes.AsSpan(0, 16));
    }
}
