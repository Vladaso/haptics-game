using System;

// Pure, engine-independent haptic logic. Lives in its own assembly (HapticsGame.Core)
// so it can be unit-tested without a running scene, hardware, or networking.
//
// The runtime MonoBehaviours (HapticDriver, PlayerHealth) delegate to these functions,
// so the unit tests exercise the exact logic that ships — not a copy of it.
public static class HapticMath
{
    // Clamp a requested actuator gain into the safe [0, max] range.
    //
    // This is the burn-out protection for the physical coils: no matter what a caller
    // requests, the value handed to the audio/ASIO layer is never above the hardware
    // ceiling and never negative.
    public static float ClampGain(float requested, float max)
    {
        if (max < 0f) max = 0f;
        if (requested < 0f) return 0f;
        if (requested > max) return max;
        return requested;
    }

    // Normalise a value into 0..1 against a maximum (e.g. current HP / max HP for a bar).
    // A non-positive max yields 0 so callers never divide by zero.
    public static float Normalise01(float value, float max)
    {
        if (max <= 0f) return 0f;
        float n = value / max;
        if (n < 0f) return 0f;
        if (n > 1f) return 1f;
        return n;
    }

    // Map a damage source direction (in the player's local space, normalised) to the
    // body channel that should fire. Mirrors the rig wiring in HapticBodyChannels.
    //
    //   localX > 0  → player's right        localY < 0 → below (feet)
    //   localZ > 0  → in front (chest)      localZ < 0 → behind (back)
    public static int DirectionToChannel(float localX, float localY, float localZ)
    {
        if (Math.Abs(localX) > 0.6f && localY < 0f)
            return localX > 0f ? HapticBodyChannels.FootBHeel : HapticBodyChannels.FootAHeel;
        if (localZ > 0.3f)  return HapticBodyChannels.Chest;
        if (localZ < -0.3f) return HapticBodyChannels.Back;
        return HapticBodyChannels.Chest;
    }
}
