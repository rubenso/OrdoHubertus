namespace OrdoHuberti.Shared.Services;

/// <summary>
/// Oznámí menu, že se do seznamů Normovaná / Nenormovaná přenesla zvěř. Menu pak krátce zabliká a ukáže počet přenesených záznamů.
/// </summary>
public sealed class ListTransferNotifier : IDisposable
{
    private static readonly TimeSpan Visible = TimeSpan.FromSeconds(12);
    private Timer? timer;

    public int Normovana { get; private set; }
    public int Nenormovana { get; private set; }

    /// <summary>Mění se s každým oznámením; slouží k restartu animace.</summary>
    public int Version { get; private set; }

    public event Action? Changed;

    /// <summary>Jen při novém přenosu zvěře (ne při zhasnutí čísla); seznamy se podle něj znovu načtou.</summary>
    public event Action? Transferred;

    /// <summary>Plán chovu a lovu změnil někdo mimo stránku Plány (např. Diana); parametr je rok začátku hospodářského roku.</summary>
    public event Action<int>? PlanChanged;

    public void NotifyPlanChanged(int year) => PlanChanged?.Invoke(year);

    public void Notify(int normovana, int nenormovana)
    {
        if (normovana == 0 && nenormovana == 0) return;
        Normovana = normovana;
        Nenormovana = nenormovana;
        Version++;
        Transferred?.Invoke();
        Changed?.Invoke();
        timer?.Dispose();
        timer = new Timer(_ => Clear(), null, Visible, Timeout.InfiniteTimeSpan);
    }

    public void Clear()
    {
        if (Normovana == 0 && Nenormovana == 0) return;
        Normovana = Nenormovana = 0;
        Changed?.Invoke();
    }

    public void Dispose() => timer?.Dispose();
}
