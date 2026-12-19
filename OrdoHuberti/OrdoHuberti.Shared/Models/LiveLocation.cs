namespace OrdoHuberti.Shared.Models;

/// <summary>Poslední sdílená poloha člena. Jeden řádek na člena; přepisuje se a nesynchronizuje se.</summary>
public class MemberLocation
{
    public Guid MemberId { get; set; }
    public Guid TenantId { get; set; }
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public double Accuracy { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>Poloha člena připravená pro mapu.</summary>
public sealed record SharedPosition(Guid MemberId, string Name, double Latitude, double Longitude, double Accuracy, DateTime UpdatedAt);

public static class LiveLocation
{
    /// <summary>Nabídka intervalů obnovení v sekundách a výchozí hodnota.</summary>
    public static readonly int[] IntervalOptions = { 5, 10, 30, 60 };
    public const int DefaultSeconds = 10;

    /// <summary>Po této době bez aktualizace se poloha na mapě nezobrazuje (musí být delší než nejdelší interval + čekání na GPS).</summary>
    public static readonly TimeSpan StaleAfter = TimeSpan.FromSeconds(90);

    /// <summary>Přesnost horší než tato hodnota (m) znamená pravděpodobně jen přibližnou polohu.</summary>
    public const double ImpreciseAboveM = 100;
}

/// <summary>Zvolený interval obnovení (odesílání polohy i obnova mapy) pro jednoho uživatele; ukládá se v prohlížeči.</summary>
public sealed class LocationPrefs
{
    public int Seconds { get; private set; } = LiveLocation.DefaultSeconds;

    public void Set(int seconds)
    {
        if (LiveLocation.IntervalOptions.Contains(seconds)) Seconds = seconds;
    }

    /// <summary>Zda právě běží sdílení polohy (nastavuje přepínač).</summary>
    public bool Sharing { get; set; }

    /// <summary>Zjištěný problém s polohou: "denied" (zakázáno), "imprecise" (jen přibližná) nebo null.</summary>
    public string? Issue { get; private set; }
    public double IssueAccuracy { get; private set; }

    public event Action? IssueChanged;
    public event Action? RetryRequested;

    public void SetIssue(string? issue, double accuracy = 0)
    {
        if (Issue == issue && IssueAccuracy == accuracy) return;
        Issue = issue;
        IssueAccuracy = accuracy;
        IssueChanged?.Invoke();
    }

    public void RequestRetry() => RetryRequested?.Invoke();
}
