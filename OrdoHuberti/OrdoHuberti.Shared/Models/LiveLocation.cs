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
    /// <summary>Jak často telefon posílá polohu a mapa ji obnovuje.</summary>
    public static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(5);

    /// <summary>Po této době bez aktualizace se poloha na mapě nezobrazuje.</summary>
    public static readonly TimeSpan StaleAfter = TimeSpan.FromSeconds(45);
}
