using UnityEngine;

public enum ResonanceWaveformType
{
    SinglePeak,
    SplitPeak,
    DelayedEcho,
    Heartbeat,
    Ringing,
    Damped,
    Noise
}

public sealed class ResonanceMaterialProfile
{
    public ResonanceMaterialKind Kind { get; }
    public ResonanceWaveformType WaveformType { get; }
    public string DisplayName { get; }
    public string DiagnosticText { get; }
    public Color SignalColor { get; }
    public float BaseFrequencyHz { get; }
    public float Noise { get; }
    public float EchoDelaySeconds { get; }
    public float ResponseStrength { get; }

    private ResonanceMaterialProfile(
        ResonanceMaterialKind kind,
        ResonanceWaveformType waveformType,
        string displayName,
        string diagnosticText,
        Color signalColor,
        float baseFrequencyHz,
        float noise,
        float echoDelaySeconds,
        float responseStrength)
    {
        Kind = kind;
        WaveformType = waveformType;
        DisplayName = displayName;
        DiagnosticText = diagnosticText;
        SignalColor = signalColor;
        BaseFrequencyHz = baseFrequencyHz;
        Noise = noise;
        EchoDelaySeconds = echoDelaySeconds;
        ResponseStrength = responseStrength;
    }

    public static ResonanceMaterialProfile Get(ResonanceMaterialKind kind)
    {
        switch (kind)
        {
            case ResonanceMaterialKind.StableStone:
                return new ResonanceMaterialProfile(
                    kind,
                    ResonanceWaveformType.SinglePeak,
                    "Stable Stone",
                    "Clean single return. Safe structural material.",
                    new Color(0.48f, 0.78f, 1f),
                    34f,
                    0.04f,
                    0.02f,
                    1f);
            case ResonanceMaterialKind.CrackedStone:
                return new ResonanceMaterialProfile(
                    kind,
                    ResonanceWaveformType.SplitPeak,
                    "Cracked Stone",
                    "Split return. Internal fracture detected.",
                    new Color(1f, 0.73f, 0.29f),
                    47f,
                    0.18f,
                    0.05f,
                    0.9f);
            case ResonanceMaterialKind.HollowRelic:
                return new ResonanceMaterialProfile(
                    kind,
                    ResonanceWaveformType.DelayedEcho,
                    "Hollow Relic",
                    "Delayed internal echo. Cavity or buried chamber.",
                    new Color(0.68f, 0.52f, 1f),
                    28f,
                    0.1f,
                    0.35f,
                    1.05f);
            case ResonanceMaterialKind.LivingRoot:
                return new ResonanceMaterialProfile(
                    kind,
                    ResonanceWaveformType.Heartbeat,
                    "Living Root",
                    "Periodic organic return. Root network is active.",
                    new Color(0.39f, 1f, 0.62f),
                    22f,
                    0.12f,
                    0.12f,
                    0.95f);
            case ResonanceMaterialKind.RichCrystal:
                return new ResonanceMaterialProfile(
                    kind,
                    ResonanceWaveformType.Ringing,
                    "Rich Crystal",
                    "Decaying harmonic resonance. High-energy deposit.",
                    new Color(0.38f, 1f, 0.95f),
                    64f,
                    0.07f,
                    0.08f,
                    1.18f);
            case ResonanceMaterialKind.WaterPocket:
                return new ResonanceMaterialProfile(
                    kind,
                    ResonanceWaveformType.Damped,
                    "Subsurface Water Lens",
                    "Damped low-velocity return. Saturated ground pocket.",
                    new Color(0.16f, 0.62f, 1f),
                    18f,
                    0.2f,
                    0.24f,
                    0.86f);
            case ResonanceMaterialKind.UnstableRift:
                return new ResonanceMaterialProfile(
                    kind,
                    ResonanceWaveformType.Noise,
                    "Unstable Rift Matter",
                    "Chaotic return. Avoid extraction or direct contact.",
                    new Color(1f, 0.25f, 0.82f),
                    56f,
                    0.65f,
                    0.18f,
                    1.25f);
            case ResonanceMaterialKind.FishSchool:
                return new ResonanceMaterialProfile(
                    kind,
                    ResonanceWaveformType.Heartbeat,
                    "Fish School",
                    "Mobile biological signature with surface displacement.",
                    new Color(0.45f, 1f, 0.78f),
                    19f,
                    0.16f,
                    0.10f,
                    0.80f);
            default:
                return Get(ResonanceMaterialKind.StableStone);
        }
    }
}
