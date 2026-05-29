using UnityEngine;

/// <summary>
/// Deer — peaceful grazer that watches threats and flees when pressured.
///
/// Drives:  Fear (threats), Hunger (metabolic)
/// Behaviours:
///   Graze       — walks slowly near home when hungry
///   Watch       — holds, faces nearest threat when afraid
///   Flee        — sprints away from threat when fear + proximity cross threshold
///   ReturnHome  — walks back toward home when wandered far and not afraid
///   Rest        — idles as default low-demand filler
/// </summary>
public sealed class DeerBrain : IAnimalBrain
{
    // ── Behaviour names ──────────────────────────────────────────────────────
    private const string Graze      = "Graze";
    private const string Watch      = "Watch";
    private const string Flee       = "Flee";
    private const string ReturnHome = "ReturnHome";
    private const string Rest       = "Rest";

    // ── Drive dynamics ───────────────────────────────────────────────────────
    private const float FearDecay      = 0.10f; // /s passive decay
    private const float MetabolicRate  = 0.020f; // /s hunger rise
    private const float ForageRate     = 0.14f;  // /s hunger drop while grazing
    private const float ThreatRange    = 26f;    // perception horizon

    // Threat weights: how much a predator / player proximity elevates fear.
    private const float TigerWeight    = 1.0f;
    private const float PlayerWeight   = 0.38f;
    private const float AlarmWeight    = 0.45f;

    // ── Action-selection ─────────────────────────────────────────────────────
    private const float Stickiness    = 0.15f;

    // ── Brain state ──────────────────────────────────────────────────────────
    private AnimalAgent self;
    private Vector3     grazeTarget;
    private float       nextGrazePickTime;
    private MotorIntent cachedFleeIntent;
    private string      lastBehavior = "";

    public string DebugLabel { get; private set; } = "Deer/Rest";

    // ── IAnimalBrain ──────────────────────────────────────────────────────────

    public void OnInit(AnimalAgent agent, Transform playerHint)
    {
        self        = agent;
        grazeTarget = agent.Home;
    }

    public DriveState UpdateDrives(in DriveState current, in AnimalPerception p, float dt)
    {
        DriveState next = current;

        float threat = 0f;
        if (p.HasNearestPredator)
            threat += TigerWeight  * Mathf.Clamp01(1f - p.NearestPredator.Distance / ThreatRange);
        if (p.HasNearestPlayer)
            threat += PlayerWeight * Mathf.Clamp01(1f - p.NearestPlayer.Distance   / ThreatRange);
        if (p.HasRecentAlarm && p.AlarmAge < 2f)
            threat += AlarmWeight  * Mathf.Clamp01(1f - Vector3.Distance(p.SelfPosition, p.AlarmPosition) / 18f);

        next.Fear   += threat * dt - FearDecay * dt;
        next.Hunger += MetabolicRate * dt;
        if (self.CurrentBehavior == Graze)
            next.Hunger -= ForageRate * dt;

        return DriveState.Clamp01(next);
    }

    public string SelectBehavior(in DriveState d, in AnimalPerception p, string current)
    {
        float homeDist    = Vector3.Distance(p.SelfPosition, self.Home);
        float threatDist  = p.NearestThreatDistance;

        // Demand for each behaviour
        float dGraze  = 0.70f * d.Hunger - 0.55f * d.Fear
                      + 0.08f * Mathf.Clamp01(1f - homeDist / 14f);
        float dWatch  = p.HasNearestPredator || p.HasNearestPlayer
                      ? 0.50f * d.Fear + (threatDist < 14f ? 0.25f : 0f)
                      : 0f;
        float dFlee   = ComputeFleeDemand(d, p);
        float dReturn = 0.38f * Mathf.Clamp01(homeDist / 14f) - 0.28f * d.Fear;
        float dRest   = 0.28f - 0.48f * d.Fear - 0.28f * d.Hunger;

        // Stickiness: currently active behaviour gets a bonus
        if (current == Graze)      dGraze  += Stickiness;
        else if (current == Watch) dWatch  += Stickiness;
        else if (current == Flee)  dFlee   += Stickiness;
        else if (current == ReturnHome) dReturn += Stickiness;
        else if (current == Rest)  dRest   += Stickiness;

        string best = ArgMax(
            (Graze, dGraze), (Watch, dWatch), (Flee, dFlee),
            (ReturnHome, dReturn), (Rest, dRest));

        DebugLabel = $"Deer/{best} F:{d.Fear:0.00} H:{d.Hunger:0.00}";
        return best;
    }

    public MotorIntent ComputeMotor(string behavior, in AnimalPerception p)
    {
        bool changedBehavior = behavior != lastBehavior;
        lastBehavior = behavior;

        switch (behavior)
        {
            case Graze:
                if (changedBehavior || Time.time >= nextGrazePickTime
                    || Vector3.Distance(p.SelfPosition, grazeTarget) < 1.2f)
                {
                    grazeTarget       = PickNear(self.Home, 11f);
                    nextGrazePickTime = Time.time + Random.Range(4f, 9f);
                }
                return MotorIntent.MoveTo(grazeTarget, sprint: false);

            case Watch:
                return MotorIntent.Hold(p.NearestThreatPosition, p.SelfPosition);

            case Flee:
                // Recompute flee target only when first entering Flee or target reached.
                if (changedBehavior
                    || Vector3.Distance(p.SelfPosition, cachedFleeIntent.TargetPosition) < 2f)
                {
                    cachedFleeIntent = MotorIntent.Bolt(p.SelfPosition, p.NearestThreatPosition, 13f);
                }
                return cachedFleeIntent;

            case ReturnHome:
                return MotorIntent.MoveTo(self.Home, sprint: false);

            case Rest:
            default:
                return MotorIntent.Hold(p.SelfPosition + p.SelfForward, p.SelfPosition);
        }
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private static float ComputeFleeDemand(in DriveState d, in AnimalPerception p)
    {
        if (d.Fear < 0.35f) return 0f;

        float demand = 0f;
        // Tiger: longer awareness range
        if (p.HasNearestPredator)
            demand = Mathf.Max(demand, 2.5f * d.Fear * Mathf.Clamp01(1f - p.NearestPredator.Distance / 16f));
        // Player: shorter awareness range
        if (p.HasNearestPlayer)
            demand = Mathf.Max(demand, 2.0f * d.Fear * Mathf.Clamp01(1f - p.NearestPlayer.Distance / 8f));
        return demand;
    }

    private static string ArgMax(params (string name, float demand)[] opts)
    {
        string best = opts[0].name;
        float  max  = opts[0].demand;
        for (int i = 1; i < opts.Length; i++)
        {
            if (opts[i].demand > max) { max = opts[i].demand; best = opts[i].name; }
        }
        return best;
    }

    private static Vector3 PickNear(Vector3 center, float radius)
    {
        for (int i = 0; i < 8; i++)
        {
            Vector2 c   = Random.insideUnitCircle * radius;
            Vector3 pos = center + new Vector3(c.x, 0f, c.y);
            if (Physics.Raycast(pos + Vector3.up * 15f, Vector3.down, out RaycastHit hit,
                                 30f, ~0, QueryTriggerInteraction.Ignore)
                && hit.normal.y >= 0.5f)
                return hit.point + Vector3.up * 0.06f;
        }
        return center;
    }
}
