using UnityEngine;

public sealed class ResonanceScanResult
{
    public bool HasHit { get; }
    public ResonanceSource Source { get; }
    public ResonanceMaterialProfile Profile { get; }
    public float DistanceMeters { get; }
    public float Confidence { get; }
    public float EchoDelaySeconds { get; }
    public Vector3 WorldDirection { get; }
    public float[] Waveform { get; }
    public ResonanceHapticSignal[] HapticSignals { get; }

    // Biological returns from nearby AnimalAgent instances within scan cone.
    // Empty array when no animals are in range.
    public BiologicalReturn[] BiologicalReturns { get; set; } = System.Array.Empty<BiologicalReturn>();

    public ResonanceScanResult(
        ResonanceSource source,
        ResonanceMaterialProfile profile,
        float distanceMeters,
        float confidence,
        float echoDelaySeconds,
        Vector3 worldDirection,
        float[] waveform,
        ResonanceHapticSignal[] hapticSignals)
    {
        HasHit = source != null;
        Source = source;
        Profile = profile;
        DistanceMeters = distanceMeters;
        Confidence = confidence;
        EchoDelaySeconds = echoDelaySeconds;
        WorldDirection = worldDirection;
        Waveform = waveform;
        HapticSignals = hapticSignals;
    }

    public static ResonanceScanResult NoSignal()
    {
        return new ResonanceScanResult(
            null,
            null,
            0f,
            0f,
            0f,
            Vector3.zero,
            ResonanceScanSimulator.CreateFlatWaveform(),
            new ResonanceHapticSignal[4]
            {
                new ResonanceHapticSignal(ResonanceHapticChannel.Chest, ResonanceHapticPattern.Pulse, 0f, 0f, 0f),
                new ResonanceHapticSignal(ResonanceHapticChannel.Back, ResonanceHapticPattern.Pulse, 0f, 0f, 0f),
                new ResonanceHapticSignal(ResonanceHapticChannel.LeftLeg, ResonanceHapticPattern.Pulse, 0f, 0f, 0f),
                new ResonanceHapticSignal(ResonanceHapticChannel.RightLeg, ResonanceHapticPattern.Pulse, 0f, 0f, 0f)
            });
    }
}
