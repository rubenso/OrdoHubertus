using OrdoHuberti.Control.Data;

namespace OrdoHuberti.Control.Services;

/// <summary>Stav licence odvozený ze stavu instance a platnosti objednávky; nic se neukládá, takže nemůže být zastaralý.</summary>
public static class LicenseInfo
{
    public const int SoonDays = 30;

    public static (string Text, string Css) Evaluate(Instance instance, Order? order, DateOnly today)
    {
        if (instance.Status == InstanceStatus.Suspended) return ("Pozastavená", "suspended");
        if (instance.Status == InstanceStatus.Draft) return ("Nezaložená", "draft");
        if (order?.ValidTo is not { } to) return (instance.Status == InstanceStatus.Trial ? "Zkušební, bez data konce" : "Bez omezení", instance.Status.ToString().ToLowerInvariant());
        if (to < today) return ("Vypršela", "expired");
        if (to.DayNumber - today.DayNumber <= SoonDays) return ("Brzy končí", "soon");
        return (instance.Status == InstanceStatus.Trial ? "Zkušební" : "Platná", instance.Status.ToString().ToLowerInvariant());
    }

    public static int? DaysLeft(Order? order, DateOnly today) => order?.ValidTo is { } to ? to.DayNumber - today.DayNumber : null;
}
