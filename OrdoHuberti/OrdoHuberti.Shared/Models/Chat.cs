namespace OrdoHuberti.Shared.Models;

/// <summary>Bod trasy člena sdílejícího polohu. Uchovává se jen několik dní a nesynchronizuje se.</summary>
public class LocationTrackPoint
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid MemberId { get; set; }
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public DateTime At { get; set; }
}

public sealed record TrackPoint(double Latitude, double Longitude, DateTime At);

/// <summary>Zpráva mezi členy při honu. ToMemberId je prázdné u zprávy všem; příkaz je zpráva všem od vedení.</summary>
public class ChatMessage
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid FromMemberId { get; set; }
    public Guid? ToMemberId { get; set; }
    public string Text { get; set; } = "";
    public bool IsCommand { get; set; }
    public DateTime SentAt { get; set; }
}

/// <summary>Zpráva připravená k zobrazení; čas je v UTC.</summary>
public sealed record ChatLine(Guid Id, Guid FromMemberId, string FromName, Guid? ToMemberId, string? ToName, string Text, bool IsCommand, DateTime SentAt);
