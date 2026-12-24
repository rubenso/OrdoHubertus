using OrdoHuberti.Shared.Models;

namespace OrdoHuberti.Shared.Services;

/// <summary>
/// Seznam zvěře spolku. Do výběrů se nabízí jen zvěř zařazená hospodářem do seznamu Normovaná nebo Nenormovaná;
/// názvy se ale umí určit i pro starší záznamy, jejichž zvěř už zařazená není.
/// </summary>
public sealed class GameLookup
{
    private readonly Dictionary<Guid, GameSeason> _byId;

    public GameLookup(IEnumerable<GameSeason> all)
    {
        _byId = all.GroupBy(g => g.Id).ToDictionary(g => g.Key, g => g.First());
        Selectable = _byId.Values
            .Where(g => !g.IsDeleted && (g.IsNormovana || g.IsNenormovana))
            .OrderBy(g => g.SpeciesName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(g => g.AgeSexCategory, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public static GameLookup Empty { get; } = new(Array.Empty<GameSeason>());

    /// <summary>Všechny platné řádky katalogu zvěře bez ohledu na zařazení do Normovaná/Nenormovaná (náhrada pro honitbu, která zatím nic nezařadila).</summary>
    public IReadOnlyList<GameSeason> AllRows => _byId.Values.Where(g => !g.IsDeleted).OrderBy(g => g.SpeciesName, StringComparer.CurrentCultureIgnoreCase).ThenBy(g => g.AgeSexCategory, StringComparer.CurrentCultureIgnoreCase).ToList();

    /// <summary>Řádky, ze kterých lze vybírat.</summary>
    public IReadOnlyList<GameSeason> Selectable { get; }

    public bool Has(Guid id) => _byId.ContainsKey(id);

    public GameSeason? Find(Guid id) => _byId.GetValueOrDefault(id);

    public string Name(Guid id) => _byId.TryGetValue(id, out var g) ? g.DisplayName : "—";

    public string Species(Guid id) => _byId.TryGetValue(id, out var g) ? g.SpeciesName : "—";

    public string Category(Guid id) => _byId.TryGetValue(id, out var g) ? g.CategoryText : "";

    /// <summary>Názvy druhů k výběru; aktuálně uložená hodnota se přidá, i když už zařazená není.</summary>
    public IReadOnlyList<string> SpeciesNames(Guid? include = null, string? includeName = null)
    {
        var names = Selectable.Select(g => g.SpeciesName).ToList();
        if (include is { } id && _byId.TryGetValue(id, out var cur)) names.Add(cur.SpeciesName);
        if (!string.IsNullOrWhiteSpace(includeName)) names.Add(includeName);
        return names.Distinct(StringComparer.CurrentCultureIgnoreCase).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>Kategorie (pohlaví a věk) zvolené zvěře; aktuálně uložený řádek se přidá, i když už zařazený není.</summary>
    public IReadOnlyList<GameSeason> Categories(string? species, Guid? include = null)
    {
        if (string.IsNullOrWhiteSpace(species)) return Array.Empty<GameSeason>();
        var rows = Selectable.Where(g => g.SpeciesName.Equals(species, StringComparison.CurrentCultureIgnoreCase)).ToList();
        if (include is { } id && _byId.TryGetValue(id, out var cur) && rows.All(r => r.Id != id)
            && cur.SpeciesName.Equals(species, StringComparison.CurrentCultureIgnoreCase))
            rows.Add(cur);
        return rows;
    }
}
