using OrdoHuberti.Shared.Models;

namespace OrdoHuberti.Shared.Services;

/// <summary>Aktivní honitba (spolek). Na webu se určuje podle přihlášeného uživatele, na mobilu je jediná.</summary>
public interface ITenantContext
{
    Tenant Current { get; }
}

/// <summary>Seznam honiteb, mezi kterými může oprávněný uživatel přepínat (jen na webu).</summary>
public interface IHonitbaDirectory
{
    IReadOnlyList<Tenant> All();

    /// <summary>Honitby nabízené uživateli k přepnutí: bez vypnutých a bez těch „jen pro členy“, kde uživatel (podle e-mailu) není členem. Aktuální a domovská honitba zůstávají.</summary>
    IReadOnlyList<Tenant> Selectable(string? email, Guid? homeTenantId, Guid currentTenantId);
}

public interface IMemberService
{
    Task<IReadOnlyList<Member>> GetAllAsync();
    Task AddAsync(Member member);
    /// <summary>Upraví údaje člena kromě role (ta má vlastní kontrolu oprávnění).</summary>
    Task UpdateAsync(Member member);
    Task SetRoleAsync(Guid id, MemberRole role);
    /// <summary>Nastaví příznak administrátora; kontrolu oprávnění (jen administrátor) dělá volající.</summary>
    Task SetAdminAsync(Guid id, bool isAdmin);
    Task RemoveAsync(Guid id);
}

public interface IEventService
{
    Task<IReadOnlyList<HuntEvent>> GetAllAsync();
    Task AddAsync(HuntEvent item);
    Task UpdateAsync(HuntEvent item);
    /// <summary>Zruší (smaže) akci; ze zařízení se smazání přenese synchronizací.</summary>
    Task RemoveAsync(Guid id);
    Task SetAttendanceAsync(Guid eventId, Guid memberId, AttendanceStatus status);
}

public interface IHarvestService
{
    Task<IReadOnlyList<HarvestRecord>> GetRecordsAsync(int year);
    /// <summary>Úlovky s přiřazenou plombou ze všech let (podklad pro přehled plomb).</summary>
    Task<IReadOnlyList<HarvestRecord>> GetTaggedRecordsAsync();
    Task<IReadOnlyList<PlanProgress>> GetPlanProgressAsync(int year);
    Task AddRecordAsync(HarvestRecord record);
    Task UpdateRecordAsync(HarvestRecord record);
    Task RemoveRecordAsync(Guid id);
    Task SetPlanAsync(int year, Guid gameId, int plannedCount);
}

/// <summary>Seznam zvěře spolku (Doby lovu) jako podklad pro všechny výběry zvěře v aplikaci.</summary>
public interface IGameCatalogService
{
    /// <summary>Všechny řádky seznamu včetně smažených, aby šel zobrazit název i u starších záznamů.</summary>
    Task<GameLookup> GetAsync();
}

/// <summary>
/// Společné ukládání záznamů nových modulů (nástěnka, finance, krmení, škody…).
/// Pracuje vždy jen s aktivním spolkem; oprávnění hlídá uživatelské rozhraní.
/// </summary>
public interface ICrudService<T> where T : TenantEntity
{
    Task<IReadOnlyList<T>> GetAllAsync();
    Task AddAsync(T item);
    Task UpdateAsync(T item);
    Task RemoveAsync(Guid id);
}

/// <summary>Sdílení polohy účastníků v honitbě. Používá webová aplikace v prohlížeči telefonu.</summary>
public interface ILocationService
{
    /// <summary>Uloží polohu. Mimo zahájenou akci ji nepřijme, je-li člen dál za hranicí honitby než <see cref="LiveTracking.AutoOffMeters"/>.</summary>
    Task<ShareOutcome> ShareAsync(Guid memberId, double latitude, double longitude, double accuracy);
    /// <summary>Vypne sdílení. Při zahájené akci se nevypne.</summary>
    Task StopAsync(Guid memberId);
    Task<IReadOnlyList<SharedPosition>> GetActiveAsync();
    /// <summary>Trasy členů, kteří právě sdílejí polohu, od zadaného okamžiku (UTC).</summary>
    Task<IReadOnlyList<MemberTrack>> GetTracksAsync(DateTime sinceUtc);
    /// <summary>Právě zahájená akce, nebo null.</summary>
    Task<HuntSessionInfo?> GetSessionAsync();
    Task StartSessionAsync(Guid memberId, string title);
    Task EndSessionAsync();
    /// <summary>Trasa člena od zadaného okamžiku (UTC), nejstarší bod první.</summary>
    Task<IReadOnlyList<TrackPoint>> GetTrackAsync(Guid memberId, DateTime sinceUtc);
}

/// <summary>Fotografie úlovků. Seznam je bez obsahu snímků (<see cref="HarvestPhoto.Data"/> je prázdné); obsah vrací <see cref="GetDataAsync"/>.</summary>
public interface IHarvestPhotoService
{
    Task<IReadOnlyDictionary<Guid, int>> GetCountsAsync();
    Task<IReadOnlyList<HarvestPhoto>> GetListAsync(Guid recordId);
    Task<byte[]?> GetDataAsync(Guid photoId);
    /// <summary>Uloží snímek k úlovku; vrací jeho id.</summary>
    Task<Guid> AddAsync(Guid recordId, byte[] data, string contentType, DateTime takenAtUtc, double? latitude, double? longitude);
    Task RemoveAsync(Guid photoId);
}

/// <summary>Snímek pořízený fotoaparátem zařízení, případně s polohou v okamžiku focení.</summary>
public sealed record CapturedPhoto(byte[] Data, string ContentType, DateTime TakenAtUtc, double? Latitude, double? Longitude);

/// <summary>Fotoaparát a GPS zařízení. Registruje ho jen mobilní aplikace; na webu služba není.</summary>
public interface IPhotoCapture
{
    /// <summary>Otevře fotoaparát. Vrací null, když uživatel focení zrušil nebo není povolen přístup.</summary>
    Task<CapturedPhoto?> CaptureAsync();
}

public interface IGroundService
{
    Task<HuntingGround?> GetGroundAsync();
    Task<IReadOnlyList<PointOfInterest>> GetPointsAsync();
    Task AddPointAsync(PointOfInterest point);
    Task UpdatePointAsync(PointOfInterest point);
    Task RemovePointAsync(Guid id);
}
