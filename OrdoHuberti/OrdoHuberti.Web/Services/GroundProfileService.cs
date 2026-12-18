using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using OrdoHuberti.Data;
using OrdoHuberti.Shared.Models;
using OrdoHuberti.Shared.Services;

namespace OrdoHuberti.Web.Services;

public sealed class GroundProfile
{
    public Guid Id { get; set; }
    [Required(ErrorMessage = "Vyplňte název honitby."), StringLength(200)]
    public string Name { get; set; } = "";
    [EnumDataType(typeof(GroundType), ErrorMessage = "Vyberte platný typ honitby.")] public GroundType Type { get; set; } = GroundType.Free;
    [StringLength(100)] public string? Code { get; set; }
    [StringLength(100)] public string? UhulCode { get; set; }
    [StringLength(200)] public string? Region { get; set; }
    [StringLength(200)] public string? District { get; set; }
    [StringLength(1000)] public string? Note { get; set; }
    [Range(typeof(decimal), "0", "10000000", ErrorMessage = "Výměra musí být mezi 0 a 10 000 000 ha.")]
    public decimal AreaHa { get; set; }
    [StringLength(200)] public string? Municipality { get; set; }
    [EnumDataType(typeof(GroundPartyType), ErrorMessage = "Vyberte platný typ držitele.")] public GroundPartyType? HolderType { get; set; }
    [StringLength(200)] public string? HolderName { get; set; }
    [StringLength(500)] public string? HolderAddress { get; set; }
    [RegularExpression(@"[0-9]{8}", ErrorMessage = "IČO musí obsahovat osm číslic.")] public string? HolderIco { get; set; }
    [StringLength(200)] public string? HolderContact { get; set; }
    [EnumDataType(typeof(GroundPartyType), ErrorMessage = "Vyberte platný typ uživatele.")] public GroundPartyType? UserType { get; set; }
    [StringLength(200)] public string? UserName { get; set; }
    [StringLength(500)] public string? UserAddress { get; set; }
    [RegularExpression(@"[0-9]{8}", ErrorMessage = "IČO musí obsahovat osm číslic.")] public string? UserIco { get; set; }
    [StringLength(200)] public string? UserContact { get; set; }
}

public sealed class GroundProfileService
{
    private readonly IDbContextFactory<AppDbContext> _factory;
    private readonly ITenantContext _tenant;

    public GroundProfileService(IDbContextFactory<AppDbContext> factory, ITenantContext tenant)
    {
        _factory = factory;
        _tenant = tenant;
    }

    private async Task AuthorizeAsync(AppDbContext db, ClaimsPrincipal principal)
    {
        if (principal.Identity?.IsAuthenticated != true || principal.GetTenantId() != _tenant.Current.Id ||
            principal.GetMemberId() is not { } memberId || _tenant.Current.Id == Guid.Empty)
            throw new UnauthorizedAccessException();

        var member = await db.Members.AsNoTracking().SingleOrDefaultAsync(m => m.Id == memberId && m.TenantId == _tenant.Current.Id);
        if (member is null || !Policies.IsManage(member.Role)) throw new UnauthorizedAccessException();
    }

    public async Task<GroundProfile?> GetAsync(ClaimsPrincipal principal)
    {
        await using var db = await _factory.CreateDbContextAsync();
        await AuthorizeAsync(db, principal);
        var ground = await db.Grounds.AsNoTracking().Where(g => g.TenantId == _tenant.Current.Id).OrderBy(g => g.Name).FirstOrDefaultAsync();
        if (ground is null) return null;
        return new GroundProfile
        {
            Id = ground.Id, Name = ground.Name, Type = ground.Type, Code = ground.Code, AreaHa = ground.AreaHa, Municipality = ground.Municipality,
            UhulCode = ground.UhulCode, Region = ground.Region, District = ground.District, Note = ground.Note,
            HolderType = ground.HolderType, HolderName = ground.HolderName, HolderAddress = ground.HolderAddress, HolderIco = ground.HolderIco, HolderContact = ground.HolderContact,
            UserType = ground.UserType, UserName = ground.UserName, UserAddress = ground.UserAddress, UserIco = ground.UserIco, UserContact = ground.UserContact
        };
    }

    public async Task SaveAsync(ClaimsPrincipal principal, GroundProfile profile)
    {
        Validator.ValidateObject(profile, new ValidationContext(profile), validateAllProperties: true);
        await using var db = await _factory.CreateDbContextAsync();
        await AuthorizeAsync(db, principal);
        var ground = await db.Grounds.SingleOrDefaultAsync(g => g.Id == profile.Id && g.TenantId == _tenant.Current.Id)
            ?? throw new KeyNotFoundException("Honitba nebyla nalezena.");
        ground.Name = profile.Name.Trim();
        ground.Type = profile.Type;
        ground.Code = profile.Code;
        ground.UhulCode = profile.UhulCode;
        ground.Region = profile.Region;
        ground.District = profile.District;
        ground.Note = profile.Note;
        ground.AreaHa = profile.AreaHa;
        ground.Municipality = profile.Municipality;
        ground.HolderType = profile.HolderType;
        ground.HolderName = profile.HolderName;
        ground.HolderAddress = profile.HolderAddress;
        ground.HolderIco = profile.HolderIco;
        ground.HolderContact = profile.HolderContact;
        ground.UserType = profile.UserType;
        ground.UserName = profile.UserName;
        ground.UserAddress = profile.UserAddress;
        ground.UserIco = profile.UserIco;
        ground.UserContact = profile.UserContact;
        await db.SaveChangesAsync();
    }
}
