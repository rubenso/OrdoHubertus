using System.Security.Cryptography;
using System.Text;
using OrdoHuberti.Shared.Models;

namespace OrdoHuberti.Data;

/// <summary>Výchozí doby lovu podle Zákona o myslivosti (§ 1, § 2a, § 3) pro spolek, který je ještě nemá.</summary>
internal static class GameSeasonCatalog
{
    private const string Sparkata = "Sparkatá zvěř";
    private const string Drobna = "Drobná zvěř srstnatá";
    private const string Selmy = "Selmy";
    private const string Pernata = "Pernatá zvěř";
    private const string Nepuvodni = "Nepůvodní a invazní druhy";

    private const string Vsechny = "všechny";
    private const string Mlade = "mládě";
    private const string ZverDo2 = "zvěř do 2 let věku";

    private const string Odchylna = "Odchylná doba lovu dle § 2a (do 31. 3. 2030)";
    private const string OdchylnaObora = Odchylna + "; v oboře celoročně";
    private const string Prvni = "Dle § 1";
    private const string Regulace = "Celoroční regulace dle vyhlášky č. 454/2021 Sb.";
    private const string Selmovy = "Do konce února; v oblastech chovu tetřeva, tetřívka, jeřábka a koroptve celoročně";
    private const string Bazantnice = "Pouze v bažantnici a samostatné bažantnici (mimo ni hájena)";

    private sealed record Row(
        string Category, string Species, string AgeSex, string? ShortName,
        int FromMonth, int FromDay, int ToMonth, int ToDay, string? Note);

    private static readonly Row[] Rows =
    [
        new(Sparkata, "Prase divoké", Vsechny, null, 1, 1, 12, 31, "Celoročně dle § 1"),
        new(Sparkata, "Jelen evropský", "jelen", "jelen", 7, 1, 1, 31, OdchylnaObora),
        new(Sparkata, "Jelen evropský", "laň", "laň", 8, 1, 1, 31, OdchylnaObora),
        new(Sparkata, "Jelen evropský", ZverDo2, Mlade, 1, 1, 12, 31, Odchylna),
        new(Sparkata, "Daněk skvrnitý", "daněk", "daněk", 7, 1, 1, 31, OdchylnaObora),
        new(Sparkata, "Daněk skvrnitý", "daněla", "daněla", 8, 1, 1, 31, OdchylnaObora),
        new(Sparkata, "Daněk skvrnitý", ZverDo2, Mlade, 1, 1, 12, 31, Odchylna),
        new(Sparkata, "Sika japonský", "jelen", "jelen", 7, 1, 1, 31, OdchylnaObora),
        new(Sparkata, "Sika japonský", "laň", "laň", 8, 1, 1, 31, OdchylnaObora),
        new(Sparkata, "Sika japonský", ZverDo2, Mlade, 1, 1, 12, 31, Odchylna),
        new(Sparkata, "Sika Dybowského", "jelen", "jelen", 7, 1, 1, 31, OdchylnaObora),
        new(Sparkata, "Sika Dybowského", "laň", "laň", 8, 1, 1, 31, OdchylnaObora),
        new(Sparkata, "Sika Dybowského", ZverDo2, Mlade, 1, 1, 12, 31, Odchylna),
        new(Sparkata, "Muflon", "muflon", "muflon", 7, 1, 3, 31, OdchylnaObora),
        new(Sparkata, "Muflon", "muflonka", "muflonka", 7, 1, 12, 31, OdchylnaObora),
        new(Sparkata, "Muflon", ZverDo2, Mlade, 1, 1, 12, 31, Odchylna),
        new(Sparkata, "Srnec obecný", "srnec", "srnec", 5, 1, 9, 30, "Dle § 1 i § 2a; v oboře celoročně"),
        new(Sparkata, "Srnec obecný", "srna", "srna", 8, 1, 12, 31, OdchylnaObora),
        new(Sparkata, "Srnec obecný", ZverDo2, Mlade, 1, 1, 12, 31, Odchylna),
        new(Sparkata, "Kamzík horský", "kamzík, kamzice, kamzice", null, 10, 1, 12, 31, OdchylnaObora),
        new(Sparkata, "Jelenec běloocasý", "jelen, laň, kolouch", null, 9, 1, 12, 31, "Dle § 1; v oboře celoročně"),
        new(Sparkata, "Koza bezoárová", "kozel, koza, kuzle", null, 9, 1, 12, 31, "Dle § 1; v oboře celoročně"),
        new(Drobna, "Zajíc polní", Vsechny, null, 11, 1, 12, 31, "S dravcem 1. 9.–31. 12., odchytem 1. 1.–31. 1., v oplocených vinicích celoročně"),
        new(Drobna, "Králík divoký", Vsechny, null, 9, 1, 12, 31, "V oplocených vinicích celoročně (vyhláška č. 64/2025 Sb.)"),
        new(Drobna, "Ondatra pižmová", Vsechny, null, 11, 1, 2, 28, "Do konce února (v přestupném roce 29. 2.)"),
        new(Selmy, "Liška obecná", Vsechny, null, 7, 1, 2, 28, Selmovy),
        new(Selmy, "Kuna lesní", Vsechny, null, 11, 1, 2, 28, Selmovy),
        new(Selmy, "Kuna skalní", Vsechny, null, 11, 1, 2, 28, Selmovy),
        new(Selmy, "Jezevec lesní", Vsechny, null, 9, 1, 11, 30, "V oblastech chovu tetřeva, tetřívka, jeřábka a koroptve celoročně"),
        new(Pernata, "Bažant obecný", "kohout", "kohout", 10, 16, 1, 31, "V bažantnici celoročně; s dravcem 1. 9.–31. 1., odchytem 1. 1.–31. 3."),
        new(Pernata, "Bažant obecný", "slepice", "slepice", 1, 1, 12, 31, Bazantnice),
        new(Pernata, "Bažant královský", "kohout", "kohout", 10, 16, 3, 15, "V bažantnici kohout i slepice celoročně"),
        new(Pernata, "Bažant královský", "slepice", "slepice", 1, 1, 12, 31, Bazantnice),
        new(Pernata, "Orebice rudá", Vsechny, null, 9, 1, 2, 28, "Do konce února; v bažantnici (i s dravcem) celoročně"),
        new(Pernata, "Krocan divoký", "krocan a krůta", null, 10, 1, 12, 31, "Krocan navíc 15. 3.–15. 4.; v bažantnici celoročně"),
        new(Pernata, "Perlička obecná", Vsechny, null, 10, 16, 12, 31, "V bažantnici celoročně"),
        new(Pernata, "Kachna divoká", Vsechny, null, 9, 1, 11, 30, Prvni),
        new(Pernata, "Husa polní", Vsechny, null, 8, 16, 1, 15, "Pouze na společných lovech (dle § 3)"),
        new(Pernata, "Husa velká", Vsechny, null, 8, 16, 1, 15, "Pouze na společných lovech (dle § 3)"),
        new(Pernata, "Husa běločelá", Vsechny, null, 8, 16, 1, 15, "Pouze na společných lovech (dle § 3)"),
        new(Pernata, "Holub hřivnáč", Vsechny, null, 8, 1, 10, 31, Prvni),
        new(Pernata, "Hrdlička zahradní", Vsechny, null, 10, 16, 2, 15, Prvni),
        new(Pernata, "Straka obecná", Vsechny, null, 7, 1, 2, 28, "Do konce února"),
        new(Pernata, "Vrána obecná", Vsechny, null, 7, 1, 2, 28, "Do konce února"),
        new(Nepuvodni, "Mýval severní", Vsechny, null, 1, 1, 12, 31, Regulace),
        new(Nepuvodni, "Psík mývalovitý", Vsechny, null, 1, 1, 12, 31, Regulace),
        new(Nepuvodni, "Norek americký", Vsechny, null, 1, 1, 12, 31, Regulace),
        new(Nepuvodni, "Nutrie říční", Vsechny, null, 1, 1, 12, 31, Regulace),
        new(Nepuvodni, "Husice nilská", Vsechny, null, 1, 1, 12, 31, Regulace),
    ];

    public static IEnumerable<GameSeason> Create(Guid tenantId) =>
        Rows.Select((r, i) => new GameSeason
        {
            Id = CreateId(tenantId, i + 1),
            TenantId = tenantId,
            Category = r.Category,
            SpeciesName = r.Species,
            AgeSexCategory = r.AgeSex,
            ShortName = r.ShortName,
            FromMonth = r.FromMonth,
            FromDay = r.FromDay,
            ToMonth = r.ToMonth,
            ToDay = r.ToDay,
            Note = r.Note,
        });

    // Id je odvozené z pořadí řádku, aby opakovaný zápis nevytvořil duplicity.
    private static Guid CreateId(Guid tenantId, int position)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"{tenantId:N}|GameSeason|{position}"));
        return new Guid(bytes.AsSpan(0, 16));
    }
}
