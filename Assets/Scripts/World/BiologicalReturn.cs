/// <summary>
/// A single biological signal detected by the resonance scanner.
/// Built by ResonanceScanSimulator from nearby AnimalAgent instances.
/// Read by ResonanceProbeHud for display and by haptic bridge for output.
/// </summary>
public sealed class BiologicalReturn
{
    public string Species    { get; }  // "Cervid", "Galliform", "Felid", "Canid"
    public string Behavior   { get; }  // current behaviour name from SyncVar
    public float  Fear       { get; }  // [0,1] synced drive value
    public float  Hunger     { get; }  // [0,1] synced drive value
    public float  Distance   { get; }  // metres from scanner origin
    public float  Confidence { get; }  // [0,1] based on distance + focus angle

    public BiologicalReturn(
        string species, string behavior,
        float fear, float hunger,
        float distance, float confidence)
    {
        Species    = species;
        Behavior   = behavior;
        Fear       = fear;
        Hunger     = hunger;
        Distance   = distance;
        Confidence = confidence;
    }

    public static string SpeciesName(AnimalEcosystemRole role) => role switch
    {
        AnimalEcosystemRole.Companion => "Canid",
        AnimalEcosystemRole.Grazer    => "Cervid",
        AnimalEcosystemRole.Skittish  => "Galliform",
        AnimalEcosystemRole.Predator  => "Felid",
        _                             => "Unknown"
    };
}
