namespace OrdoHuberti.Shared.Models;

/// <summary>Změny entit přenášené mezi zařízením a serverem.</summary>
public class ChangeSet
{
    public Tenant? Tenant { get; set; }
    public List<HuntingGround> Grounds { get; set; } = new();
    public List<Member> Members { get; set; } = new();
    public List<HuntEvent> Events { get; set; } = new();
    public List<HarvestPlanItem> PlanItems { get; set; } = new();
    public List<HarvestRecord> Records { get; set; } = new();
    public List<PointOfInterest> Points { get; set; } = new();

    /// <summary>Seznam zvěře spolku; zařízení ho jen přijímá, odeslané řádky server ignoruje.</summary>
    public List<GameSeason> GameSeasons { get; set; } = new();

    /// <summary>Plomby spolku; zařízení je jen přijímá (výběr plomby u úlovku, přehled plomb), odeslané řádky server ignoruje.</summary>
    public List<GameTag> GameTags { get; set; } = new();

    /// <summary>Nahlášení úlovků: hospodář dostane všechna, ostatní jen vlastní.</summary>
    public List<HarvestReport> Reports { get; set; } = new();

    public int Count => (Tenant is null ? 0 : 1) + Grounds.Count + Members.Count + Events.Count + PlanItems.Count + Records.Count + Points.Count + GameSeasons.Count + GameTags.Count + Reports.Count;
}

public class SyncRequest
{
    /// <summary>Čas serveru z poslední synchronizace; server vrátí vše změněné později.</summary>
    public DateTime? Since { get; set; }
    public ChangeSet Changes { get; set; } = new();
}

public class SyncResponse
{
    public DateTime ServerTime { get; set; }
    public ChangeSet Changes { get; set; } = new();

    /// <summary>Počet odeslaných změn, které server nepřijal (chybějící oprávnění nebo novější verze na serveru).</summary>
    public int Rejected { get; set; }

    /// <summary>Id odeslaných řádků, které server nepřijal.</summary>
    public List<Guid> RejectedIds { get; set; } = new();
}

public class LoginRequest
{
    public string Email { get; set; } = "";
    public string Password { get; set; } = "";
}

public class UserProfile
{
    public string Email { get; set; } = "";
    public Guid? MemberId { get; set; }
    public string FullName { get; set; } = "";
    public MemberRole Role { get; set; }
    public Guid TenantId { get; set; }
    public string TenantName { get; set; } = "";
}
