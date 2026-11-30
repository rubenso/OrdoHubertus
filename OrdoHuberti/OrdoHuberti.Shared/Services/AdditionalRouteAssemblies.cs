using System.Reflection;

namespace OrdoHuberti.Shared.Services;

/// <summary>Další sestavení se stránkami, které má směrování najít (např. přihlašovací stránka webu).</summary>
public sealed class AdditionalRouteAssemblies
{
    public AdditionalRouteAssemblies(params Assembly[] assemblies) => Assemblies = assemblies;

    public IEnumerable<Assembly> Assemblies { get; }
}
