using System.Security.Claims;

namespace OrdoHuberti.Shared.Models;

public static class UserExtensions
{
    public static MemberRole? GetRole(this ClaimsPrincipal user) =>
        Enum.TryParse<MemberRole>(user.FindFirst(ClaimTypes.Role)?.Value, out var role) ? role : null;

    public static Guid? GetMemberId(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirst(OrdoClaims.MemberId)?.Value, out var id) ? id : null;

    public static Guid? GetTenantId(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirst(OrdoClaims.TenantId)?.Value, out var id) ? id : null;

    public static Guid? GetHomeTenantId(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirst(OrdoClaims.HomeTenantId)?.Value, out var id) ? id : user.GetTenantId();

    public static Guid? GetHomeMemberId(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirst(OrdoClaims.HomeMemberId)?.Value, out var id) ? id : user.GetMemberId();

    public static bool IsHospodar(this ClaimsPrincipal user) => user.GetRole() is { } r && Policies.IsHospodar(r);

    public static bool IsAdministrator(this ClaimsPrincipal user) =>
        user.GetRole() is { } r && Policies.IsAdministrator(r, user.HasClaim(OrdoClaims.IsAdmin, "1"));

    public static bool CanSwitchHonitba(this ClaimsPrincipal user) => user.HasClaim(OrdoClaims.CanSwitchHonitba, "1");

    public static bool CanViewAs(this ClaimsPrincipal user) => user.HasClaim(OrdoClaims.CanViewAs, "1");

    /// <summary>Skutečná role administrátora, pokud aplikaci právě vidí jako jiná role.</summary>
    public static MemberRole? GetViewAsRealRole(this ClaimsPrincipal user) =>
        Enum.TryParse<MemberRole>(user.FindFirst(OrdoClaims.ViewAs)?.Value, out var r) ? r : null;

    public static ClaimsPrincipal ToPrincipal(this UserProfile p, string authenticationType = "ordo")
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.Name, string.IsNullOrWhiteSpace(p.FullName) ? p.Email : p.FullName),
            new(ClaimTypes.Email, p.Email),
            new(ClaimTypes.Role, p.Role.ToString()),
            new(OrdoClaims.TenantId, p.TenantId.ToString())
        };
        if (p.MemberId is { } m) claims.Add(new Claim(OrdoClaims.MemberId, m.ToString()));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType));
    }
}
