using System.Collections.Generic;

public static class ResonanceSurveyInventory
{
    private static readonly HashSet<ResonanceMaterialKind> recoveredKinds = new();

    public static int Count => recoveredKinds.Count;

    public static void Clear()
    {
        recoveredKinds.Clear();
    }

    public static bool Has(ResonanceMaterialKind kind)
    {
        return recoveredKinds.Contains(kind);
    }

    public static bool Recover(ResonanceMaterialKind kind)
    {
        return recoveredKinds.Add(kind);
    }

    public static string Summary()
    {
        string stable = Has(ResonanceMaterialKind.StableStone) ? "Stone:ok" : "Stone:--";
        string root = Has(ResonanceMaterialKind.LivingRoot) ? "Root:ok" : "Root:--";
        string crystal = Has(ResonanceMaterialKind.RichCrystal) ? "Crystal:ok" : "Crystal:--";
        return $"{stable}  {root}  {crystal}";
    }

    public static bool HasCoreRepairSet()
    {
        return Has(ResonanceMaterialKind.StableStone)
            && Has(ResonanceMaterialKind.LivingRoot)
            && Has(ResonanceMaterialKind.RichCrystal);
    }
}
