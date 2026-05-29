using UnityEngine;

/// <summary>
/// Tiger — slow stalking predator driven by hunger. Gives up when not closing.
///
/// Drives:  Hunger only (fear not modelled for this role in v1)
/// Behaviours:
///   Patrol     — default; wide slow loop when not hunting
///   Stalk      — slow deliberate approach toward target
///   Charge     — sprint once close
///   Disengage  — walk away after giving up; cooldown before re-targeting
///   Rest       — when hunger is very low (well-fed, not pursuing)
///
/// Give-up condition (windowed gradient):
///   Every 6 seconds, compare current distance to target against distance
///   6 seconds ago. If not closing (< 1m progress), demand for Disengage
///   rises sharply. This produces visible give-up behaviour.
/// </summary>
public sealed class TigerBrain : IAnimalBrain
{
    private const string Patrol    = "Patrol";
    private const string Stalk     = "Stalk";
    private const string Charge    = "Charge";
    private const string Disengage = "Disengage";
    private const string Rest      = "Rest";

    private const float MetabolicRate  = 0.012f;  // /s — slower than prey
    private const float HuntedFeedRate = 0.08f;   // /s hunger drop while in Stalk/Charge
    private const float Stickiness     = 0.18f;
    private const float GiveUpInterval = 6f;       // seconds between gradient samples
    private const float GiveUpMinClose = 1.0f;     // must close at least this far per interval

    private AnimalAgent self;
    private Vector3     patrolTarget;
    private float       nextPatrolTime;
    private MotorIntent cachedChargeIntent;
    private string      lastBehavior = "";

    // Give-up state
    private float lastDistanceSample = float.PositiveInfinity;
    private float lastSampleTime;
    private float giveUpDemand;          // elevated while not closing on target
    private float disengageUntil;        // timestamp; cannot re-target before this

    public string DebugLabel { get; private set; } = "Tiger/Patrol";

    public void OnInit(AnimalAgent agent, Transform playerHint)
    {
        self          = agent;
        patrolTarget  = agent.Home;
        lastSampleTime = Time.time;
    }

    public DriveState UpdateDrives(in DriveState current, in AnimalPerception p, float dt)
    {
        DriveState next = current;
        next.Hunger += MetabolicRate * dt;

        bool inHunt = self.CurrentBehavior == Stalk || self.CurrentBehavior == Charge;
        if (inHunt) next.Hunger -= HuntedFeedRate * dt;

        // ---- Windowed gradient give-up ----
        if (inHunt && p.HasNearestPrey)
        {
            float now = p.Now;
            if (now - lastSampleTime >= GiveUpInterval)
            {
                float dist = p.NearestPrey.Distance;
                float progress = lastDistanceSample - dist;
                giveUpDemand      = progress < GiveUpMinClose ? 0.9f : 0f;
                lastDistanceSample = dist;
                lastSampleTime     = now;
            }
        }
        else
        {
            // Reset when not hunting
            giveUpDemand      = 0f;
            lastDistanceSample = float.PositiveInfinity;
            lastSampleTime     = p.Now;
        }

        return DriveState.Clamp01(next);
    }

    public string SelectBehavior(in DriveState d, in AnimalPerception p, string current)
    {
        bool   hasPrey    = p.HasNearestPrey;
        bool   hasPlayer  = p.HasNearestPlayer;
        float  preyDist   = hasPrey   ? p.NearestPrey.Distance   : float.PositiveInfinity;
        float  playerDist = hasPlayer ? p.NearestPlayer.Distance  : float.PositiveInfinity;
        bool   cooldown   = p.Now < disengageUntil;

        // Prefer prey; fall back to player if very hungry and no prey
        bool hasTarget  = (!cooldown) && (hasPrey || (hasPlayer && playerDist < 25f && d.Hunger > 0.5f));
        float targetDist = hasPrey ? preyDist : playerDist;

        float dPatrol    = 0.30f - 0.40f * d.Hunger - (hasTarget ? 0.20f : 0f);
        float dStalk     = hasTarget ? 0.55f * d.Hunger * Mathf.Clamp01(1f - targetDist / 30f) + 0.28f : 0f;
        float dCharge    = hasTarget && targetDist < 12f ? 0.88f * d.Hunger + 0.35f : 0f;
        float dDisengage = giveUpDemand;
        float dRest      = 0.32f * (1f - d.Hunger) - (hasTarget ? 0.40f : 0f);

        if (current == Patrol)    dPatrol    += Stickiness;
        else if (current == Stalk)     dStalk     += Stickiness;
        else if (current == Charge)    dCharge    += Stickiness;
        else if (current == Disengage) dDisengage += Stickiness;
        else if (current == Rest)      dRest      += Stickiness;

        // Force disengage if cooldown active
        if (cooldown)
        {
            dStalk  = 0f;
            dCharge = 0f;
            dDisengage = Mathf.Max(dDisengage, 0.6f);
        }

        string best = ArgMax(
            (Patrol, dPatrol), (Stalk, dStalk), (Charge, dCharge),
            (Disengage, dDisengage), (Rest, dRest));

        // When entering Disengage, set cooldown
        if (best == Disengage && current != Disengage)
            disengageUntil = p.Now + 6f;

        DebugLabel = $"Tiger/{best} H:{d.Hunger:0.00} GU:{giveUpDemand:0.0}";
        return best;
    }

    public MotorIntent ComputeMotor(string behavior, in AnimalPerception p)
    {
        bool changed = behavior != lastBehavior;
        lastBehavior = behavior;

        bool   hasPrey   = p.HasNearestPrey;
        bool   hasPlayer = p.HasNearestPlayer;
        Vector3 targetPos = hasPrey   ? p.NearestPrey.WorldPosition
                          : hasPlayer ? p.NearestPlayer.WorldPosition
                          : p.SelfPosition;

        switch (behavior)
        {
            case Patrol:
                if (changed || Time.time >= nextPatrolTime
                    || Vector3.Distance(p.SelfPosition, patrolTarget) < 1.5f)
                {
                    Vector2 arc   = Random.insideUnitCircle.normalized * Random.Range(10f, 18f);
                    patrolTarget  = self.Home + new Vector3(arc.x, 0f, arc.y);
                    nextPatrolTime = Time.time + Random.Range(6f, 12f);
                }
                return MotorIntent.MoveTo(patrolTarget, sprint: false);

            case Stalk:
                return MotorIntent.MoveTo(targetPos, sprint: false);

            case Charge:
                if (changed
                    || Vector3.Distance(p.SelfPosition, cachedChargeIntent.TargetPosition) < 2f)
                    cachedChargeIntent = MotorIntent.MoveTo(targetPos, sprint: true);
                return cachedChargeIntent;

            case Disengage:
            {
                // Walk away from last target
                Vector3 away = p.SelfPosition - targetPos;
                away.y = 0f;
                if (away.sqrMagnitude < 0.1f) away = Random.insideUnitSphere;
                away.y = 0f;
                return MotorIntent.MoveTo(p.SelfPosition + away.normalized * 12f, sprint: false);
            }

            case Rest:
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
