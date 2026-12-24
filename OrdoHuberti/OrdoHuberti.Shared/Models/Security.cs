using Microsoft.AspNetCore.Authorization;

namespace OrdoHuberti.Shared.Models;

public static class OrdoClaims
{
    public const string MemberId = "ordo:member";
    public const string TenantId = "ordo:tenant";

    /// <summary>Honitba, do které uživatel patří (TenantId je aktivní honitba, která se může přepnout).</summary>
    public const string HomeTenantId = "ordo:home-tenant";

    public const string HomeMemberId = "ordo:home-member";

    /// <summary>Uživatel smí přepínat honitby (hospodář, předseda, administrátor).</summary>
    public const string CanSwitchHonitba = "ordo:switch-honitba";

    /// <summary>Člen má příznak administrátora (viz Member.IsAdmin).</summary>
    public const string IsAdmin = "ordo:admin";

    /// <summary>Skutečný administrátor smí zobrazit aplikaci očima jiné role.</summary>
    public const string CanViewAs = "ordo:can-view-as";

    /// <summary>Právě zobrazená role se liší od skutečné; hodnotou je skutečná role administrátora.</summary>
    public const string ViewAs = "ordo:view-as";
}

public static class Policies
{
    /// <summary>Hospodář, předseda, administrátor: spravují členy, akce, plán a honitbu.</summary>
    public const string Manage = "Manage";

    /// <summary>Výbor (včetně pokladníka): vidí osobní údaje členů.</summary>
    public const string Staff = "Staff";

    /// <summary>Všichni kromě hostů: vidí honitbu a lovecký deník a zapisují úlovky.</summary>
    public const string FullMember = "FullMember";
    public const string MapView = "MapView";

    /// <summary>Administrátor: příznak u člena, hospodář nebo role Administrátor.</summary>
    public const string Admin = "Admin";

    /// <summary>Hospodář (a role Administrátor): zařazuje zvěř do seznamů Normovaná a Nenormovaná. Předseda je jen vidí.</summary>
    public const string Hospodar = "Hospodar";

    public static readonly MemberRole[] HospodarRoles = { MemberRole.Manager, MemberRole.Admin };
    public static readonly MemberRole[] ManageRoles = { MemberRole.Manager, MemberRole.Chairman, MemberRole.Admin };
    public static readonly MemberRole[] StaffRoles = { MemberRole.Manager, MemberRole.Chairman, MemberRole.Treasurer, MemberRole.Admin };
    public static readonly MemberRole[] FullMemberRoles = { MemberRole.Member, MemberRole.Manager, MemberRole.Chairman, MemberRole.Treasurer, MemberRole.Admin };

    public static bool IsManage(MemberRole r) => ManageRoles.Contains(r);
    public static bool IsStaff(MemberRole r) => StaffRoles.Contains(r);
    public static bool IsFullMember(MemberRole r) => FullMemberRoles.Contains(r);

    /// <summary>Host, honec a adept členský příspěvek neplatí.</summary>
    public static bool PaysFee(MemberRole r) => IsFullMember(r);

    /// <summary>Mapu honitby (jen prohlížení) vidí i honci a adepti.</summary>
    public static bool IsMapViewer(MemberRole r) => IsFullMember(r) || r is MemberRole.Beater or MemberRole.Candidate or MemberRole.Guest;
    public static bool IsHospodar(MemberRole r) => HospodarRoles.Contains(r);

    /// <summary>Hospodář je administrátor vždy; ostatní funkce jen s příznakem.</summary>
    public static bool IsAdministrator(MemberRole r, bool flag) => flag || IsHospodar(r);

    public static void Configure(AuthorizationOptions o)
    {
        o.AddPolicy(Manage, p => p.RequireAuthenticatedUser().RequireRole(ManageRoles.Select(r => r.ToString())));
        o.AddPolicy(Staff, p => p.RequireAuthenticatedUser().RequireRole(StaffRoles.Select(r => r.ToString())));
        o.AddPolicy(FullMember, p => p.RequireAuthenticatedUser().RequireRole(FullMemberRoles.Select(r => r.ToString())));
        o.AddPolicy(MapView, p => p.RequireAuthenticatedUser().RequireRole(FullMemberRoles.Append(MemberRole.Beater).Append(MemberRole.Candidate).Append(MemberRole.Guest).Select(r => r.ToString())));
        o.AddPolicy(Admin, p => p.RequireAuthenticatedUser().RequireAssertion(c => c.User.IsAdministrator()));
        o.AddPolicy(Hospodar, p => p.RequireAuthenticatedUser().RequireRole(HospodarRoles.Select(r => r.ToString())));
    }
}
