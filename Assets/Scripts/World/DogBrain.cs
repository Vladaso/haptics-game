using UnityEngine;

/// <summary>
/// Dog — bonded companion. Latches to one player at init; switches only if that
/// player is lost. Drive is Excitement, set by owner movement.
///
/// Drives:  Excitement (owner activity)
/// Behaviours:
///   Pursue   — run toward owner when too far
///   Orbit    — circle owner when close + excited
///   Rest     — sit near owner when calm
///   Defend   — position between owner and a nearby tiger; emits haptic warning
///   Search   — walk to last owner position when owner lost
///
/// Bond:
///   At OnInit, the brain records the nearest player transform as the bonded owner.
///   The bond can switch only if the owner is null or has been > 40m away for > 5s.
/// </summary>
public sealed class DogBrain : IAnimalBrain
{
    private const string Pursue  = "Pursue";
    private const string Orbit   = "Orbit";
    private const string Rest    = "Rest";
    private const string Defend  = "Defend";
    private const string Search  = "Search";

    private const float ExcitementRise  = 0.90f;  // /s when owner moving
    private const float ExcitementDecay = 0.35f;  // /s when owner still
    private const float OwnerMoveThreshold = 0.5f; // m/s to count as "moving"
    private const float Stickiness = 0.14f;

    private const float PursueRange  = 6f;  // enters Pursue above this
    private const float ArriveRange  = 2f;  // exits Pursue below this (hysteresis)
    private const float BondLoseRange = 40f;
    private const float BondLoseTime  = 5f;
    private const float DefendRange   = 14f; // tiger within this of owner triggers Defend

    private AnimalAgent self;
    private Transform   bondedOwner;
    private Vector3     bondedLastPos;
    private float       farFromOwnerSince = float.PositiveInfinity;
    private Vector3     orbitTarget;
    private float       nextOrbitPickTime;
    private string      lastBehavior = "";

    public string DebugLabel { get; private set; } = "Dog/Rest";

    public void OnInit(AnimalAgent agent, Transform playerHint)
    {
        self = agent;
        // Use the spawner-provided player transform as the initial bond.
        // Fall back to FindNearestPlayer if no hint was given (e.g. offline spawn).
        bondedOwner   = playerHint ?? FindNearestPlayer(agent.transform.position);
        bondedLastPos = bondedOwner != null ? bondedOwner.position : agent.transform.position;
        orbitTarget   = agent.Home;
    }

    public DriveState UpdateDrives(in DriveState current, in AnimalPerception p, float dt)
    {
        DriveState next = current;

        // Excitement rises when the bonded owner is moving.
        float ownerSpeed = bondedOwner != null
            ? Vector3.Distance(bondedOwner.position, bondedLastPos) / Mathf.Max(dt, 0.01f)
            : 0f;
        if (bondedOwner != null) bondedLastPos = bondedOwner.position;

        bool ownerMoving = ownerSpeed > OwnerMoveThreshold;
        next.Excitement += ownerMoving ? ExcitementRise * dt : -ExcitementDecay * dt;

        // Bond maintenance
        MaintainBond(p);

        return DriveState.Clamp01(next);
    }

    public string SelectBehavior(in DriveState d, in AnimalPerception p, string current)
    {
        float ownerDist = bondedOwner != null
            ? Vector3.Distance(p.SelfPosition, bondedOwner.position)
            : float.PositiveInfinity;
        bool ownerLost = bondedOwner == null;

        // Defend: tiger near owner overrides everything else.
        float tigerDistToOwner = float.PositiveInfinity;
        if (p.HasNearestPredator && bondedOwner != null)
            tigerDistToOwner = Vector3.Distance(bondedOwner.position, p.NearestPredator.WorldPosition);
        float dDefend = tigerDistToOwner < DefendRange ? 1.5f : 0f;

        float dSearch  = ownerLost ? 0.9f : 0f;
        float dPursue  = (!ownerLost && ownerDist > PursueRange)
                       ? 0.60f + 0.40f * Mathf.Clamp01(ownerDist / 15f)
                       : 0f;
        float dOrbit   = (!ownerLost && ownerDist <= PursueRange)
                       ? 0.40f + 0.35f * d.Excitement
                       : 0f;
        float dRest    = (!ownerLost && ownerDist <= PursueRange)
                       ? 0.45f * (1f - d.Excitement)
                       : 0f;

        if (current == Pursue) dPursue += Stickiness;
        else if (current == Orbit)   dOrbit   += Stickiness;
        else if (current == Rest)    dRest    += Stickiness;
        else if (current == Defend)  dDefend  += Stickiness;
        else if (current == Search)  dSearch  += Stickiness;

        string best = ArgMax(
            (Defend, dDefend), (Search, dSearch), (Pursue, dPursue),
            (Orbit, dOrbit), (Rest, dRest));

        DebugLabel = $"Dog/{best} E:{d.Excitement:0.00} ownerDist:{(bondedOwner != null ? ownerDist.ToString("0.0") : "lost")}";
        return best;
    }

    public MotorIntent ComputeMotor(string behavior, in AnimalPerception p)
    {
        bool changed = behavior != lastBehavior;
        lastBehavior = behavior;

        Vector3 ownerPos = bondedOwner != null
            ? bondedOwner.position
            : self.Home;

        switch (behavior)
        {
            case Pursue:
            {
                float dist = Vector3.Distance(p.SelfPosition, ownerPos);
                return MotorIntent.MoveTo(ownerPos, sprint: dist > 9f);
            }

            case Orbit:
            {
                if (changed || Time.time >= nextOrbitPickTime
                    || Vector3.Distance(p.SelfPosition, orbitTarget) < 1f)
                {
                    float angle  = Random.Range(0f, 360f) * Mathf.Deg2Rad;
                    float radius = Random.Range(1.8f, 3.2f);
                    orbitTarget    = ownerPos + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                    nextOrbitPickTime = Time.time + Random.Range(1.5f, 3.5f);
                }
                bool sprint = Time.time % 5f < 1f; // brief sprints every ~5s
                return MotorIntent.MoveTo(orbitTarget, sprint: sprint);
            }

            case Rest:
                return MotorIntent.Hold(ownerPos, p.SelfPosition);

            case Defend:
            {
                // Position between owner and tiger
                if (p.HasNearestPredator && bondedOwner != null)
                {
                    Vector3 betweenDir = (ownerPos - p.NearestPredator.WorldPosition).normalized;
                    Vector3 defendPos  = p.NearestPredator.WorldPosition + betweenDir * 2.5f;
                    return MotorIntent.MoveTo(defendPos, sprint: false);
                }
                return MotorIntent.Hold(ownerPos, p.SelfPosition);
            }

            case Search:
                return MotorIntent.MoveTo(bondedLastPos, sprint: false);

            default:
                return MotorIntent.Hold(p.SelfPosition + p.SelfForward, p.SelfPosition);
        }
    }

    // ── Bond maintenance ─────────────────────────────────────────────────────

    private void MaintainBond(in AnimalPerception p)
    {
        if (bondedOwner != null)
        {
            float dist = Vector3.Distance(p.SelfPosition, bondedOwner.position);
            if (dist > BondLoseRange)
            {
                if (farFromOwnerSince == float.PositiveInfinity)
                    farFromOwnerSince = p.Now;
                else if (p.Now - farFromOwnerSince > BondLoseTime)
                    TryRebond(p);
            }
            else
            {
                farFromOwnerSince = float.PositiveInfinity;
            }
        }
        else
        {
            TryRebond(p);
        }
    }

    private void TryRebond(in AnimalPerception p)
    {
        Transform newOwner = FindNearestPlayer(p.SelfPosition);
        if (newOwner != null)
        {
            bondedOwner       = newOwner;
            bondedLastPos     = newOwner.position;
            farFromOwnerSince = float.PositiveInfinity;
        }
    }

    private static Transform FindNearestPlayer(Vector3 pos)
    {
        PlayerMovement[] players = Object.FindObjectsByType<PlayerMovement>(FindObjectsSortMode.None);
        Transform best  = null;
        float     bestD = float.PositiveInfinity;
        foreach (PlayerMovement pm in players)
        {
            if (pm == null) continue;
            float d = Vector3.Distance(pos, pm.transform.position);
            if (d < bestD) { bestD = d; best = pm.transform; }
        }
        return best;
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
