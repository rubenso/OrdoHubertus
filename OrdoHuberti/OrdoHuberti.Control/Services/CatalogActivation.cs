using OrdoHuberti.Control.Data;
using OrdoHuberti.Data;
using OrdoHuberti.Shared.Models;

namespace OrdoHuberti.Control.Services;

/// <summary>Převod záznamu katalogu do zadání pro založení honitby v instanci.</summary>
public static class CatalogActivation
{
    public static ProvisionRequest ToRequest(ProvisionRequest baseRequest, HonitbaCatalogEntry c, string? boundaryGeoJson)
    {
        // Držitel i uživatel jsou ve zdroji jeden řetězec „jméno, adresa“; nedělí se, aby se nic nedomýšlelo.
        var userName = !string.IsNullOrWhiteSpace(c.UserRaw) ? c.UserRaw
            : string.Join(' ', new[] { c.UserFirstName, c.UserLastName }.Where(x => !string.IsNullOrWhiteSpace(x))) is { Length: > 0 } person ? person : null;
        return baseRequest with
        {
            GroundName = c.Name, UhulCode = c.UhulCode, AreaHa = (decimal)c.AreaHa, Latitude = c.Latitude, Longitude = c.Longitude,
            MapZoom = c.SuggestedZoom, BoundaryGeoJson = boundaryGeoJson,
            Region = c.Region, District = c.District, Municipality = c.Municipality,
            HolderType = PartyType(c.OwnerType), HolderName = c.HolderRaw,
            UserType = PartyType(c.UserType), UserName = userName, UserIco = c.UserIco,
        };
    }

    private static GroundPartyType? PartyType(string? raw)
        => string.IsNullOrWhiteSpace(raw) ? null : raw.Contains("fyzick", StringComparison.OrdinalIgnoreCase) ? GroundPartyType.Individual : GroundPartyType.Organization;
}
