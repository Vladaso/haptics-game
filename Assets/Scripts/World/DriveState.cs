using UnityEngine;

/// <summary>
/// Motivational scalar state for a drive-based animal agent.
/// Values are clamped to [0,1]. All animals carry all fields; roles that
/// don't use a particular drive leave it at its default and ignore it.
/// </summary>
public struct DriveState
{
    /// Rises from perceived threats (predators, approaching players, alarms).
    /// Decays at a constant rate. High fear suppresses hunger-driven behaviours.
    public float Fear;

    /// Rises at a slow metabolic rate. Drives foraging behaviour.
    /// Drops quickly while the agent is in a foraging behaviour.
    public float Hunger;

    /// Companion-specific. Rises when owner is moving; decays when owner is still.
    /// Controls whether the dog orbits or rests near the owner.
    public float Excitement;

    public static DriveState Default => new DriveState { Hunger = 0.25f };

    public static DriveState Clamp01(DriveState d) => new DriveState
    {
        Fear      = Mathf.Clamp01(d.Fear),
        Hunger    = Mathf.Clamp01(d.Hunger),
        Excitement = Mathf.Clamp01(d.Excitement)
    };
}
