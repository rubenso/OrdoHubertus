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
