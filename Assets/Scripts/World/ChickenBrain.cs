using UnityEngine;

/// <summary>
/// Chicken — twitchy, tight-range, cluster-sensitive.
///
/// Drives:  Fear, Hunger
/// Behaviours:
///   Peck    — tiny random steps, head-down (default low-demand)
///   Look    — holds and faces threat when noticed
///   Burst   — short explosive flee, re-evaluates after
///   Cluster — moves toward nearest same-role peer for flock cohesion
/// </summary>
public sealed class ChickenBrain : IAnimalBrain
{
    private const string Peck    = "Peck";
    private const string Look    = "Look";
    private const string Burst   = "Burst";
    private const string Cluster = "Cluster";

    private const float FearDecay     = 0.18f; // chickens calm faster
    private const float MetabolicRate = 0.025f;
    private const float ForageRate    = 0.12f;
    private const float ThreatRange   = 20f;

    private const float TigerWeight  = 1.0f;
    private const float PlayerWeight = 0.45f;
    private const float AlarmWeight  = 0.65f; // more alarm-sensitive than deer
    private const float Stickiness   = 0.12f;

    private AnimalAgent self;
    private Vector3     nextPeckTarget;
    private float       nextPeckTime;
    private MotorIntent cachedBurstIntent;
    private string      lastBehavior = "";

    public string DebugLabel { get; private set; } = "Chicken/Peck";

    public void OnInit(AnimalAgent agent, Transform playerHint)
    {
        self           = agent;
        nextPeckTarget = agent.Home;
    }

    public DriveState UpdateDrives(in DriveState current, in AnimalPerception p, float dt)
    {
        DriveState next = current;

        float threat = 0f;
        if (p.HasNearestPredator)
            threat += TigerWeight  * Mathf.Clamp01(1f - p.NearestPredator.Distance / ThreatRange);
        if (p.HasNearestPlayer)
            threat += PlayerWeight * Mathf.Clamp01(1f - p.NearestPlayer.Distance   / ThreatRange);
        if (p.HasRecentAlarm && p.AlarmAge < 1.5f)
            threat += AlarmWeight  * Mathf.Clamp01(1f - Vector3.Distance(p.SelfPosition, p.AlarmPosition) / 16f);

        next.Fear   += threat * dt - FearDecay * dt;
        next.Hunger += MetabolicRate * dt;
        if (self.CurrentBehavior == Peck)
            next.Hunger -= ForageRate * dt;

        return DriveState.Clamp01(next);
    }

    public string SelectBehavior(in DriveState d, in AnimalPerception p, string current)
    {
        float threatDist  = p.NearestThreatDistance;
        float clusterDist = p.HasNearestSameRole ? p.NearestSameRole.Distance : float.PositiveInfinity;

        float dPeck    = 0.55f * d.Hunger + 0.18f - 0.50f * d.Fear;
        float dLook    = d.Fear > 0.20f ? 0.45f * d.Fear + (threatDist < 10f ? 0.22f : 0f) : 0f;
        float dBurst   = d.Fear > 0.30f
                       ? Mathf.Max(
                           2.8f * d.Fear * Mathf.Clamp01(1f - (p.HasNearestPredator ? p.NearestPredator.Distance / 12f : 1f)),
                           2.2f * d.Fear * Mathf.Clamp01(1f - (p.HasNearestPlayer   ? p.NearestPlayer.Distance   / 6f  : 1f)))
                       : 0f;
        float dCluster = p.HasNearestSameRole && clusterDist > 5f
                       ? 0.32f * Mathf.Clamp01(clusterDist / 12f) - 0.20f * d.Fear
                       : 0f;

        if (current == Peck)    dPeck    += Stickiness;
        else if (current == Look)    dLook    += Stickiness;
        else if (current == Burst)   dBurst   += Stickiness;
        else if (current == Cluster) dCluster += Stickiness;

        string best = ArgMax(
            (Peck, dPeck), (Look, dLook), (Burst, dBurst), (Cluster, dCluster));

        DebugLabel = $"Chicken/{best} F:{d.Fear:0.00} H:{d.Hunger:0.00}";
        return best;
    }

    public MotorIntent ComputeMotor(string behavior, in AnimalPerception p)
    {
        bool changed = behavior != lastBehavior;
        lastBehavior = behavior;

        switch (behavior)
        {
            case Peck:
                if (changed || Time.time >= nextPeckTime
                    || Vector3.Distance(p.SelfPosition, nextPeckTarget) < 0.6f)
                {
                    // Tiny steps close to spawn — reads as ground-pecking.
                    Vector2 step = Random.insideUnitCircle * Random.Range(0.4f, 1.1f);
                    nextPeckTarget = self.Home + new Vector3(step.x, 0f, step.y);
                    nextPeckTime   = Time.time + Random.Range(0.5f, 1.2f);
                }
                return MotorIntent.MoveTo(nextPeckTarget, sprint: false);

            case Look:
                return MotorIntent.Hold(p.NearestThreatPosition, p.SelfPosition);

            case Burst:
                if (changed
                    || Vector3.Distance(p.SelfPosition, cachedBurstIntent.TargetPosition) < 1.5f)
                {
                    // Short explosive burst — chickens scatter a short distance.
                    cachedBurstIntent = MotorIntent.Bolt(p.SelfPosition, p.NearestThreatPosition, 7f);
                }
                return cachedBurstIntent;

            case Cluster:
                if (p.HasNearestSameRole)
                    return MotorIntent.MoveTo(p.NearestSameRole.WorldPosition + Random.insideUnitSphere * 1.5f,
                                              sprint: false);
                return MotorIntent.Hold(p.SelfPosition + p.SelfForward, p.SelfPosition);

            default:
                return MotorIntent.Hold(p.SelfPosition + p.SelfForward, p.SelfPosition);
        }
    }

    private static string ArgMax(params (string name, float demand)[] opts)
    {
        string best = opts[0].name;
        float  max  = opts[0].demand;
        for (int i = 1; i < opts.Length; i++)
            if (opts[i].demand > max) { max = opts[i].demand; best = opts[i].name; }
        return best;
    }
}
