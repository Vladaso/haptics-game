using UnityEngine;

/// <summary>
/// Contract for a role-specific animal brain.
///
/// Lifecycle: OnInit called once after the agent is configured.
/// Per decision tick (0.35s, server-side only):
///   1. UpdateDrives  — integrate drive dynamics, return new DriveState
///   2. SelectBehavior — demand-based action selection, return behavior name
///   3. ComputeMotor  — translate behavior + perception into a MotorIntent
///
/// Implementations are plain C# — no MonoBehaviour, no Unity lifecycle.
/// They can maintain their own state (cached targets, timers, etc.) as fields.
/// </summary>
public interface IAnimalBrain
{
    /// <param name="playerHint">The player transform passed by the spawner, if any.
    /// Companion brains use this to set the initial bond without waiting for
    /// FindObjectsByType to find a player after spawn.</param>
    void OnInit(AnimalAgent self, Transform playerHint);

    DriveState UpdateDrives(in DriveState current, in AnimalPerception p, float dt);

    /// <param name="currentBehavior">Active behavior name; used to apply stickiness.</param>
    string SelectBehavior(in DriveState drives, in AnimalPerception p, string currentBehavior);

    MotorIntent ComputeMotor(string behavior, in AnimalPerception p);

    /// Short human-readable label for debug overlay, e.g. "Deer/Graze F:0.12 H:0.44"
    string DebugLabel { get; }
}
