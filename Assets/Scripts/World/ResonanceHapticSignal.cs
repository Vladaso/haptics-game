using UnityEngine;

public enum ResonanceHapticChannel
{
    Chest,
    Back,
    LeftLeg,
    RightLeg
}

public enum ResonanceHapticPattern
{
    Pulse,
    Echo,
    Jitter,
    Heartbeat,
    Resonance,
    Noise
}

public enum ResonanceHapticSemantic
{
    None,
    Rain,
    Storm,
    Lightning,
    ScanReturn,
    Predator,
    AnimalPanic,
    Rift,
    Portal,
    Water,
    Stop
}

public struct ResonanceHapticSignal
{
    public ResonanceHapticChannel Channel;
    public ResonanceHapticPattern Pattern;
    public float Amplitude;
    public float FrequencyHz;
    public float DurationSeconds;

    public ResonanceHapticSignal(
        ResonanceHapticChannel channel,
        ResonanceHapticPattern pattern,
        float amplitude,
        float frequencyHz,
        float durationSeconds)
    {
        Channel = channel;
        Pattern = pattern;
        Amplitude = amplitude;
        FrequencyHz = frequencyHz;
        DurationSeconds = durationSeconds;
    }
}

public struct ResonanceHapticEvent
{
    public ResonanceHapticSemantic Semantic;
    public ResonanceHapticPattern Pattern;
    public float Amplitude;
    public float FrequencyHz;
    public float DurationSeconds;
    public float Confidence;
    public int Priority;
    public Vector3 LocalDirection;
    public bool Directional;

    public ResonanceHapticEvent(
        ResonanceHapticSemantic semantic,
        ResonanceHapticPattern pattern,
        float amplitude,
        float frequencyHz,
        float durationSeconds,
        int priority,
        float confidence = 1f,
        Vector3 localDirection = default,
        bool directional = false)
    {
        Semantic = semantic;
        Pattern = pattern;
        Amplitude = Mathf.Clamp01(amplitude);
        FrequencyHz = Mathf.Max(0f, frequencyHz);
        DurationSeconds = Mathf.Max(0f, durationSeconds);
        Priority = priority;
        Confidence = Mathf.Clamp01(confidence);
        LocalDirection = localDirection;
        Directional = directional;
    }
}
