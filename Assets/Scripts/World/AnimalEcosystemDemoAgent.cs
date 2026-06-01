using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using ithappy.Animals_FREE;
using UnityEngine;

public enum AnimalEcosystemRole
{
    Grazer,
    Companion,
    Predator,
    Skittish,
    Wanderer
}

public sealed class AnimalEcosystemDemoAgent : NetworkBehaviour
{
    private const float DecisionInterval = 0.35f;
    private const float ArriveDistance = 0.85f;
    private const float PredatorStrikeDistance = 4.2f;
    private const int TraceCapacity = 40;

    private static readonly List<AnimalEcosystemDemoAgent> Agents = new();

    [SerializeField] private AnimalEcosystemRole role = AnimalEcosystemRole.Wanderer;
    [SerializeField] private float homeRadius = 9f;
    [SerializeField] private float senseRadius = 10f;
    [SerializeField] private float fleeRadius = 6f;
    [SerializeField] private float walkSpeedBias = 1f;
    [SerializeField] private float runSpeedBias = 1f;
    [SerializeField] private bool showDebugLabel = false;

    private CreatureMover mover;
    private Animator animator;
    private AnimalPathNavigator navigator;
    private Transform player;
    private Vector3 home;
    private Vector3 destination;
    private Vector3 currentAxis;
    private float nextDecisionTime;
    private float stateUntil;
    private float idleUntil;
    private float nextFootstepPulseTime;
    private float fear;
    private float curiosity;          // approach/avoid drive — competes with fear
    private string fearCause = "calm"; // dominant driver of current fear, for the stats overlay
    private float stuckTime;
    private string decisionLabel = "initialising";
    private string homeLabel = "habitat";
    private string decisionReason = "boot";
    private string targetLabel = "home";
    private Vector3 shelterPoint;
    private Vector3 threatFocusPoint;
    private Vector3 personalScatter;
    private Vector3 lastKnownPreyPosition;
    private float lastSeenPreyTime = -100f;
    private Vector3 lastPosition;
    private readonly Vector3[] tracePositions = new Vector3[TraceCapacity];
    private readonly float[] traceTimes = new float[TraceCapacity];
    private int traceCount;
    private int traceCursor;
    private float nextTraceSampleTime;
    private Vector3 lastTracePosition;
    private Vector3 lastPlayerPosition;
    private Vector3 smoothedPlayerVelocity;
    private float smoothedPlayerSpeed;
    private AnimalEcosystemScenario lastScenario;
    private bool running;
    private readonly SyncVar<float> _syncVert = new();
    private readonly SyncVar<float> _syncRunState = new();
    private AnimalState state;

    private enum AnimalState
    {
        Idle,
        Graze,
        Wander,
        Alert,
        Follow,
        Inspect,
        Flee,
        Stalk,
        Shelter,
        Warn,
        ReturnHome
    }

    public AnimalEcosystemRole Role => role;
    public Vector3 Home => home;
    public string DecisionLabel => decisionLabel;
    public float Fear => fear;
    public float Curiosity => curiosity;
    public string FearCause => fearCause;
    public bool IsFleeing => state == AnimalState.Flee;
    public bool IsSheltering => state == AnimalState.Shelter;
    public bool IsHunting => state == AnimalState.Stalk || state == AnimalState.Inspect;
    public bool IsPrey => role != AnimalEcosystemRole.Predator && role != AnimalEcosystemRole.Companion;

    public void Configure(AnimalEcosystemRole assignedRole, Transform playerTransform, Vector3 homePosition, float radius)
    {
        Configure(assignedRole, playerTransform, homePosition, radius, "habitat", homePosition, homePosition);
    }

    public void Configure(AnimalEcosystemRole assignedRole, Transform playerTransform, Vector3 homePosition, float radius, string label, Vector3 shelterPosition, Vector3 threatPosition)
    {
        role = assignedRole;
        player = playerTransform;
        home = homePosition;
        homeLabel = label;
        shelterPoint = ProjectNavigationPoint(shelterPosition, 10f);
        threatFocusPoint = ProjectNavigationPoint(threatPosition, 10f);
        Vector2 scatter = Random.insideUnitCircle.normalized * Random.Range(5.5f, 13.5f);
        personalScatter = new Vector3(scatter.x, 0f, scatter.y);
        homeRadius = Mathf.Max(3f, radius);
        senseRadius = assignedRole == AnimalEcosystemRole.Predator ? 28f : assignedRole == AnimalEcosystemRole.Grazer ? 17f : senseRadius;
        fleeRadius = assignedRole == AnimalEcosystemRole.Predator ? 0f : assignedRole == AnimalEcosystemRole.Skittish ? 11f : 8f;
        walkSpeedBias = assignedRole == AnimalEcosystemRole.Predator ? 0.9f : 0.72f;
        runSpeedBias = assignedRole == AnimalEcosystemRole.Predator ? 1f : assignedRole == AnimalEcosystemRole.Skittish ? 1f : 0.88f;
        home = ProjectNavigationPoint(homePosition, 10f);
        destination = home;
        transform.position = home;
        targetLabel = label;
        if (navigator != null)
            navigator.TryWarpToNearest(home, 10f, out _);
        lastPosition = transform.position;
        ResetTrace();
        lastPlayerPosition = player != null ? player.position : transform.position;
        lastScenario = AnimalEcosystemDemoSpawner.CurrentScenario;
        state = AnimalState.Idle;
        nextDecisionTime = Time.time + Random.Range(0.05f, DecisionInterval);
    }

    private void Awake()
    {
        mover = GetComponent<CreatureMover>();
        animator = GetComponent<Animator>();
        if (animator != null)
            animator.applyRootMotion = false;
        navigator = GetComponent<AnimalPathNavigator>();
        if (navigator == null)
            navigator = gameObject.AddComponent<AnimalPathNavigator>();
        home = transform.position;
        destination = home;
        lastPosition = transform.position;
        ResetTrace();
    }

    private void OnEnable()
    {
        if (!Agents.Contains(this))
            Agents.Add(this);
    }

    private void OnDisable()
    {
        Agents.Remove(this);
    }

    private void Update()
    {
        if (NetworkObject != null && IsSpawned && !IsServerInitialized)
        {
            if (animator != null)
            {
                animator.SetFloat("Vert", _syncVert.Value);
                animator.SetFloat("State", _syncRunState.Value);
            }
            return;
        }

        if (player == null)
        {
            player = FindNearestPlayer();
            if (player == null && Camera.main != null)
                player = Camera.main.transform.root;
        }

        UpdatePlayerMotionEstimate();

        if (Time.time >= nextDecisionTime)
        {
            nextDecisionTime = Time.time + DecisionInterval;
            AnimalState before = state;
            Decide();
            EmitVisualOnTransition(before, state);
        }

        Move();
        RecordTraceSample();
        EmitMovementHaptics();
        if (NetworkObject != null && IsSpawned && animator != null)
        {
            _syncVert.Value = animator.GetFloat("Vert");
            _syncRunState.Value = animator.GetFloat("State");
        }
    }

    public int CopyRecentTrace(Vector3[] destinationBuffer, float maxAgeSeconds)
    {
        if (destinationBuffer == null || destinationBuffer.Length == 0 || traceCount <= 0)
            return 0;

        float oldestAllowed = Time.time - Mathf.Max(0.1f, maxAgeSeconds);
        int copied = 0;
        int start = (traceCursor - traceCount + TraceCapacity) % TraceCapacity;
        for (int i = 0; i < traceCount && copied < destinationBuffer.Length; i++)
        {
            int index = (start + i) % TraceCapacity;
            if (traceTimes[index] < oldestAllowed)
                continue;

            destinationBuffer[copied++] = tracePositions[index];
        }

        return copied;
    }

    private void ResetTrace()
    {
        traceCount = 0;
        traceCursor = 0;
        nextTraceSampleTime = 0f;
        lastTracePosition = transform.position;
        AddTracePoint(transform.position);
    }

    private void RecordTraceSample()
    {
        if (Time.time < nextTraceSampleTime)
            return;

        float minDistance = running ? 0.34f : 0.52f;
        if (Vector3.Distance(transform.position, lastTracePosition) < minDistance)
            return;

        AddTracePoint(transform.position);
        lastTracePosition = transform.position;
        nextTraceSampleTime = Time.time + (running ? 0.18f : 0.32f);
    }

    private void AddTracePoint(Vector3 position)
    {
        tracePositions[traceCursor] = position;
        traceTimes[traceCursor] = Time.time;
        traceCursor = (traceCursor + 1) % TraceCapacity;
        traceCount = Mathf.Min(traceCount + 1, TraceCapacity);
    }

    private void OnGUI()
    {
        if (!showDebugLabel || Camera.main == null)
            return;

        Vector3 screen = Camera.main.WorldToScreenPoint(transform.position + Vector3.up * 2.1f);
        if (screen.z <= 0f)
            return;
        float labelRange = role == AnimalEcosystemRole.Predator ? 72f : 38f;
        if (Vector3.Distance(Camera.main.transform.position, transform.position) > labelRange)
            return;

        Rect rect = new Rect(screen.x - 108f, Screen.height - screen.y - 10f, 216f, 42f);
        GUI.depth = 490;
        GUI.color = new Color(0f, 0f, 0f, 0.42f);
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = role == AnimalEcosystemRole.Predator ? new Color(1f, 0.58f, 0.42f)
            : role == AnimalEcosystemRole.Skittish ? new Color(1f, 0.9f, 0.52f)
            : new Color(0.74f, 1f, 0.82f);
        GUI.Label(new Rect(rect.x + 5f, rect.y + 1f, rect.width - 10f, 16f), $"{role} / {state}");
        GUI.color = new Color(0.9f, 0.95f, 1f, 0.9f);
        GUI.Label(new Rect(rect.x + 5f, rect.y + 15f, rect.width - 10f, 16f), $"fear {fear:0.00} | {decisionReason}");
        GUI.color = new Color(0.74f, 0.82f, 0.82f, 0.9f);
        GUI.Label(new Rect(rect.x + 5f, rect.y + 29f, rect.width - 10f, 16f), $"target {targetLabel}");
    }

    private void Decide()
    {
        DecidePredatorPreyDemo();
    }

    private void UpdatePlayerMotionEstimate()
    {
        if (player == null)
            return;

        Vector3 rawVelocity = (player.position - lastPlayerPosition) / Mathf.Max(Time.deltaTime, 0.02f);
        float rawSpeed = rawVelocity.magnitude;
        smoothedPlayerVelocity = Vector3.Lerp(smoothedPlayerVelocity, rawVelocity, 0.18f);
        smoothedPlayerSpeed = Mathf.Lerp(smoothedPlayerSpeed, rawSpeed, 0.18f);
        lastPlayerPosition = player.position;
    }

    private float PlayerFearPressure()
    {
        // Prey (Grazer, Skittish) react to the player; Companions and Predators do not.
        if (player == null) return 0f;
        if (role == AnimalEcosystemRole.Predator || role == AnimalEcosystemRole.Companion)
            return 0f;

        Vector3 toAnimal = transform.position - player.position;
        toAnimal.y = 0f;
        float distance = toAnimal.magnitude;

        // Skittish animals react over a longer range than grazers.
        float maxRange = role == AnimalEcosystemRole.Skittish ? 16f : 12f;
        float proximity = 1f - Mathf.Clamp01(distance / maxRange);
        if (proximity <= 0f) return 0f;

        Vector3 playerVelocity = smoothedPlayerVelocity;
        playerVelocity.y = 0f;
        float approach = 0f;
        if (playerVelocity.sqrMagnitude > 0.001f && toAnimal.sqrMagnitude > 0.001f)
            approach = Mathf.Clamp01(Vector3.Dot(playerVelocity.normalized, toAnimal.normalized));

        float speedPressure = Mathf.Clamp01(smoothedPlayerSpeed / 5.5f);
        // Raised base proximity coefficient so standing near an animal still elevates fear.
        // Skittish are more sensitive to passive proximity than grazers.
        float passiveCoeff = role == AnimalEcosystemRole.Skittish ? 0.45f : 0.32f;
        return Mathf.Clamp01(passiveCoeff * proximity + 0.42f * proximity * approach * speedPressure);
    }

    private void DecidePredatorPreyDemo()
    {
        EcosystemSample sample = EcosystemEnvironmentField.Sample(transform.position);
        AnimalEcosystemScenario scenario = AnimalEcosystemDemoSpawner.CurrentScenario;
        bool scenarioChanged = scenario != lastScenario;
        if (scenarioChanged)
        {
            stateUntil = 0f;
            idleUntil = 0f;
            lastScenario = scenario;
        }

        if (!scenarioChanged && Time.time < stateUntil && DistanceToDestination() > ArriveDistance)
            return;

        if (role == AnimalEcosystemRole.Predator)
        {
            DecidePredator();
            return;
        }

        if (role == AnimalEcosystemRole.Companion)
        {
            DecideCompanion(sample);
            return;
        }

        DecidePrey(sample);
    }

    private void DecidePredator()
    {
        AnimalEcosystemScenario scenario = AnimalEcosystemDemoSpawner.CurrentScenario;
        if (scenario == AnimalEcosystemScenario.Stable || scenario == AnimalEcosystemScenario.Recovery)
        {
            state = AnimalState.Wander;
            // Tigers in stable scenario still patrol with frequent sprint bursts to feel alive.
            running = Random.value < 0.42f;
            destination = PickPatrolPoint();
            stateUntil = Time.time + Random.Range(1.0f, 2.0f);
            decisionReason = running ? "patrol sprint" : (scenario == AnimalEcosystemScenario.Stable ? "patrol" : "withdraw");
            targetLabel = homeLabel;
            decisionLabel = $"{state} | {decisionReason} | {targetLabel}";

            // Occasional aggressive approach toward the nearest player to keep things interesting
            if (player != null && Random.value < 0.18f)
            {
                float playerProx = Vector3.Distance(transform.position, player.position);
                if (playerProx > 8f && playerProx < 40f)
                {
                    Vector3 toPlayer = player.position - transform.position;
                    toPlayer.y = 0f;
                    Vector3 flank = toPlayer.sqrMagnitude > 0.1f ? Vector3.Cross(Vector3.up, toPlayer.normalized) * Random.Range(-1f, 1f) : Vector3.zero;
                    destination = PickNearWalkablePoint(transform.position + toPlayer.normalized * Random.Range(6f, 12f) + flank * 3f, 2f);
                    state = AnimalState.Stalk;
                    running = Random.value < 0.55f;
                    stateUntil = Time.time + Random.Range(1.2f, 2.2f);
                    decisionReason = "investigate player";
                    targetLabel = "player";
                    decisionLabel = $"{state} | {decisionReason}";
                }
            }
            return;
        }

        AnimalEcosystemDemoAgent prey = FindNearestPrey();
        float preyDistance = prey != null ? Vector3.Distance(transform.position, prey.transform.position) : float.PositiveInfinity;
        float playerDistance = player != null ? Vector3.Distance(transform.position, player.position) : float.PositiveInfinity;
        bool canSeePrey = prey != null && preyDistance < 58f && HasLineOfSight(prey.transform);

        if (canSeePrey)
        {
            lastKnownPreyPosition = prey.transform.position;
            lastSeenPreyTime = Time.time;
            state = AnimalState.Stalk;
            // Aggressive pursuit: sprint at almost any non-strike distance so the
            // player sees a visible chase. Previously only ran within a narrow band.
            running = preyDistance > PredatorStrikeDistance && preyDistance < 45f;
            destination = PickNearWalkablePoint(PredatorPursuitPoint(prey, preyDistance), running ? 1.0f : 2.2f);
            // Shorter committed-state so the tiger re-targets as prey turns/flees.
            stateUntil = Time.time + Random.Range(0.5f, 1.0f);
            decisionReason = preyDistance <= PredatorStrikeDistance ? "strike range" : running ? "chase visible prey" : "stalk visible prey";
            targetLabel = prey.homeLabel;
            decisionLabel = $"{state} | {decisionReason} | target prey | {homeLabel}";
            return;
        }

        if (prey != null && preyDistance < 42f)
        {
            lastKnownPreyPosition = prey.transform.position;
            lastSeenPreyTime = Time.time;
            state = AnimalState.Inspect;
            running = false;
            destination = PickNearWalkablePoint(lastKnownPreyPosition, 4.5f);
            stateUntil = Time.time + Random.Range(1.0f, 1.7f);
            decisionReason = "follow scent";
            targetLabel = prey.homeLabel;
            decisionLabel = $"{state} | scent trail | target prey";
            return;
        }

        if (Time.time - lastSeenPreyTime < 4.5f)
        {
            state = AnimalState.Inspect;
            running = false;
            destination = PickNearWalkablePoint(lastKnownPreyPosition, 3.4f);
            stateUntil = Time.time + Random.Range(1.0f, 1.8f);
            decisionReason = "search last trace";
            targetLabel = "last prey trace";
            decisionLabel = $"{state} | search last prey trace";
            return;
        }

        if (player != null && playerDistance < 34f && HasLineOfSight(player))
        {
            state = AnimalState.Stalk;
            running = false;
            Vector3 toPlayer = player.position - transform.position;
            toPlayer.y = 0f;
            Vector3 flank = toPlayer.sqrMagnitude > 0.1f ? Vector3.Cross(Vector3.up, toPlayer.normalized) : transform.right;
            destination = PickNearWalkablePoint(player.position + flank * 5f, 2.2f);
            stateUntil = Time.time + Random.Range(1.4f, 2.4f);
            decisionReason = "shadow player";
            targetLabel = "player flank";
            decisionLabel = $"{state} | {decisionReason} | ridge patrol";
            return;
        }

        state = AnimalState.Wander;
        running = false;
        destination = PickPatrolPoint();
        stateUntil = Time.time + Random.Range(2.0f, 3.2f);
        decisionReason = "patrol";
        targetLabel = homeLabel;
        decisionLabel = $"{state} | patrol | {homeLabel}";
    }

    private void DecidePrey(EcosystemSample sample)
    {
        AnimalEcosystemScenario scenario = AnimalEcosystemDemoSpawner.CurrentScenario;
        AnimalEcosystemDemoAgent predator = FindNearestPredator();
        float predatorDistance = predator != null ? Vector3.Distance(transform.position, predator.transform.position) : float.PositiveInfinity;
        float playerDistance = player != null ? Vector3.Distance(transform.position, player.position) : float.PositiveInfinity;
        float awareness = role == AnimalEcosystemRole.Skittish ? 50f : 40f;
        float panicDistance = role == AnimalEcosystemRole.Skittish ? 27f : 19f;
        float predatorFear = predator != null ? 1f - Mathf.Clamp01(predatorDistance / awareness) : 0f;
        float playerFear = PlayerFearPressure();
        if (scenario == AnimalEcosystemScenario.Stable)
            predatorFear *= 0.15f;
        float stormFear = sample.Storm * (role == AnimalEcosystemRole.Skittish ? 0.45f : 0.28f);
        float scenarioFear = scenario == AnimalEcosystemScenario.Threat
            ? (role == AnimalEcosystemRole.Skittish ? 0.62f : 0.40f)
            : scenario == AnimalEcosystemScenario.Shelter ? 0.52f
            : 0f;
        // Herd contagion: if a same-or-similar prey nearby is fleeing or sheltering, share fear.
        float herdFear = 0f;
        for (int i = 0; i < Agents.Count; i++)
        {
            AnimalEcosystemDemoAgent other = Agents[i];
            if (other == null || other == this || !other.IsPrey) continue;
            float distance = Vector3.Distance(transform.position, other.transform.position);
            if (distance > 22f) continue;
            if (!other.IsFleeing && !other.IsSheltering && other.Fear < 0.3f) continue;
            float weight = (1f - Mathf.Clamp01(distance / 22f)) * (other.IsFleeing ? 0.7f : 0.45f);
            herdFear = Mathf.Max(herdFear, weight);
        }

        float targetFear = Mathf.Clamp01(Mathf.Max(Mathf.Max(Mathf.Max(predatorFear, playerFear), scenarioFear), herdFear) + stormFear);
        fear = Mathf.MoveTowards(fear, targetFear, DecisionInterval * (targetFear > fear ? 2.4f : 1.25f));

        // Identify the dominant driver of fear so the stats overlay can explain "why".
        float maxDriver = Mathf.Max(Mathf.Max(predatorFear, playerFear), Mathf.Max(stormFear, herdFear));
        if (fear < 0.12f)                              fearCause = "calm";
        else if (maxDriver == predatorFear && predator != null) fearCause = $"PREDATOR {predatorDistance:0}m";
        else if (maxDriver == playerFear)              fearCause = $"PLAYER {playerDistance:0}m";
        else if (maxDriver == herdFear)                fearCause = "HERD alarm";
        else                                           fearCause = "STORM";

        // Curiosity drive (approach/avoid): rises when a player lingers nearby AND the
        // animal is calm; decays otherwise. Grazers act on it by approaching to inspect.
        bool playerCalmNearby = player != null && playerDistance < 12f && fear < 0.18f;
        curiosity = Mathf.Clamp01(curiosity + (playerCalmNearby ? 0.30f : -0.45f) * DecisionInterval);

        if (scenario == AnimalEcosystemScenario.Recovery)
        {
            fear = Mathf.MoveTowards(fear, 0f, DecisionInterval * 1.5f);
            if (Vector3.Distance(transform.position, home) > 2.4f)
            {
                state = AnimalState.ReturnHome;
                running = false;
                destination = PickNearWalkablePoint(home + personalScatter * 0.35f, 3.5f);
                stateUntil = Time.time + Random.Range(1.6f, 2.5f);
                decisionReason = "recover";
                targetLabel = homeLabel;
                decisionLabel = $"{state} | recover | {homeLabel}";
                return;
            }
        }

        // An imminent predator overrides everything else (storm sheltering included) —
        // a deer with a tiger 4m away must run, not stand in the shelter pose.
        bool immediateThreat = predator != null && predatorDistance < panicDistance;

        if (!immediateThreat && (scenario == AnimalEcosystemScenario.Shelter || sample.Storm > 0.58f))
        {
            state = AnimalState.Shelter;
            running = role == AnimalEcosystemRole.Skittish || sample.Storm > 0.72f;
            destination = PickNearWalkablePoint(shelterPoint + personalScatter, 9.5f);
            stateUntil = Time.time + Random.Range(2.0f, 3.2f);
            decisionReason = sample.Storm > 0.58f ? "storm shelter" : "ordered shelter";
            targetLabel = "ShelterGrove";
            decisionLabel = $"{state} | {decisionReason} | {targetLabel}";
            return;
        }

        bool skittishFlee = role == AnimalEcosystemRole.Skittish && fear > 0.20f;
        bool grazerPanic  = role == AnimalEcosystemRole.Grazer   && fear > 0.50f;
        if (immediateThreat || skittishFlee || grazerPanic)
        {
            Vector3 threatOrigin = predator != null ? predator.transform.position
                : player != null ? player.position
                : threatFocusPoint;
            Vector3 away = transform.position - threatOrigin;
            away.y = 0f;
            if (away.sqrMagnitude < 0.1f)
                away = Random.insideUnitSphere;
            away.y = 0f;
            away.Normalize();

            Vector3 toShelter = shelterPoint - transform.position;
            toShelter.y = 0f;
            if (toShelter.sqrMagnitude > 0.1f)
                toShelter.Normalize();
            Vector3 lateral = Vector3.Cross(Vector3.up, away) * Random.Range(-0.55f, 0.55f);
            // When a predator is imminent, flee straight AWAY (with lateral jink) so the
            // deer never routes toward a fixed shelter point that may sit past the predator
            // or in an unreachable spot. Only use the shelter point for storm/ordered panic
            // when there is NO close predator.
            if (immediateThreat)
            {
                Vector3 panicDir = (away + lateral).normalized;
                destination = PickDirectionalWalkablePoint(panicDir, Mathf.Lerp(12f, 22f, fear));
            }
            else
            {
                Vector3 escape = (away * 0.62f + toShelter * 0.58f + lateral + personalScatter.normalized * 0.18f).normalized;
                destination = fear > 0.70f
                    ? PickNearWalkablePoint(shelterPoint + personalScatter, 10.5f)
                    : PickDirectionalWalkablePoint(escape, Mathf.Lerp(10f, 20f, fear));
            }
            state = AnimalState.Flee;
            running = fear > 0.28f || immediateThreat;
            stateUntil = Time.time + Random.Range(1.3f, 2.5f);
            decisionReason = immediateThreat ? $"flee PREDATOR {predatorDistance:0}m" : playerFear > 0.08f ? "player pressure" : "avoid threat";
            targetLabel = immediateThreat ? "escape vector" : fear > 0.70f ? "ShelterGrove" : "escape vector";
            decisionLabel = $"{state} | {decisionReason} | shelter";
            return;
        }

        if (role == AnimalEcosystemRole.Grazer && fear > 0.22f)
        {
            state = AnimalState.Alert;
            running = false;
            destination = transform.position;
            stateUntil = Time.time + Random.Range(0.6f, 1.4f);
            decisionReason = predatorFear > playerFear ? "predator heard" : "player approach";
            targetLabel = "watch";
            decisionLabel = $"{state} | {decisionReason} | watch";
            return;
        }

        // Curiosity (grazers only): when calm and curious, approach the player to
        // investigate before resuming — the "approach" half of approach/avoid.
        if (role == AnimalEcosystemRole.Grazer && player != null
            && curiosity > 0.6f && fear < 0.15f && playerDistance > 3f && playerDistance < 12f)
        {
            state = AnimalState.Inspect;
            running = false;
            destination = PickNearWalkablePoint(player.position, 3.0f);
            threatFocusPoint = player.position;
            stateUntil = Time.time + Random.Range(1.0f, 1.8f);
            decisionReason = "curious approach";
            targetLabel = "player";
            decisionLabel = $"Inspect — curious (cur {curiosity:0.0})";
            return;
        }

        // Player nearby: animals dart/sidestep instead of standing still. Skittish bolt
        // sideways; grazers/wanderers do a quick lateral hop around the player.
        float curiosityDistance = role == AnimalEcosystemRole.Skittish ? 16f : 11f;
        if (player != null && playerFear < 0.18f)
        {
            float toPlayer = Vector3.Distance(transform.position, player.position);
            if (toPlayer < curiosityDistance && toPlayer > 1.5f && Random.value < 0.7f)
            {
                Vector3 awayDir = transform.position - player.position;
                awayDir.y = 0f;
                if (awayDir.sqrMagnitude < 0.05f) awayDir = transform.forward;
                awayDir.Normalize();
                Vector3 lateralDir = Vector3.Cross(Vector3.up, awayDir) * (Random.value < 0.5f ? 1f : -1f);
                Vector3 mix = (awayDir * 0.4f + lateralDir * 0.85f).normalized;
                float dartDistance = role == AnimalEcosystemRole.Skittish ? Random.Range(5f, 9f) : Random.Range(3f, 6f);
                destination = PickDirectionalWalkablePoint(mix, dartDistance);
                state = AnimalState.Wander;
                running = role == AnimalEcosystemRole.Skittish || Random.value < 0.5f;
                stateUntil = Time.time + Random.Range(0.6f, 1.2f);
                decisionReason = running ? "scamper" : "sidestep";
                targetLabel = "player";
                decisionLabel = $"{state} | {decisionReason} | from player";
                return;
            }
        }

        // Brief graze pauses so animals don't lock up for long stretches.
        if (Random.value < 0.15f)
        {
            state = AnimalState.Graze;
            running = false;
            idleUntil = Time.time + Random.Range(0.4f, 0.9f);
            stateUntil = idleUntil;
            destination = transform.position;
            decisionReason = "forage";
            targetLabel = homeLabel;
            decisionLabel = $"{state} | forage | {homeLabel}";
            return;
        }

        state = AnimalState.Wander;
        // Frequent sprint bursts make their motion read as alive instead of grazing in place.
        running = Random.value < 0.32f;

        // Gentle herd attraction for grazers — sometimes head toward the nearest same-role peer.
        if (role == AnimalEcosystemRole.Grazer && Random.value < 0.35f)
        {
            AnimalEcosystemDemoAgent peer = FindNearestSameRolePeer();
            if (peer != null)
            {
                float peerDistance = Vector3.Distance(transform.position, peer.transform.position);
                if (peerDistance > 4f && peerDistance < 28f)
                {
                    Vector3 toPeer = (peer.transform.position - transform.position).normalized;
                    destination = PickNearWalkablePoint(transform.position + toPeer * Mathf.Min(peerDistance - 3f, 8f), 2f);
                    stateUntil = Time.time + Random.Range(0.8f, 1.6f);
                    decisionReason = "join herd";
                    targetLabel = peer.homeLabel;
                    decisionLabel = $"{state} | herd up | {peer.homeLabel}";
                    return;
                }
            }
        }

        destination = PickHomePoint();
        stateUntil = Time.time + Random.Range(0.8f, 1.8f);
        decisionReason = running ? "scamper" : "browse";
        targetLabel = homeLabel;
        decisionLabel = $"{state} | {decisionReason} | {homeLabel}";
    }

    private AnimalEcosystemDemoAgent FindNearestSameRolePeer()
    {
        AnimalEcosystemDemoAgent best = null;
        float bestDistance = float.PositiveInfinity;
        for (int i = 0; i < Agents.Count; i++)
        {
            AnimalEcosystemDemoAgent agent = Agents[i];
            if (agent == null || agent == this || agent.role != role) continue;
            float d = Vector3.Distance(transform.position, agent.transform.position);
            if (d < bestDistance)
            {
                bestDistance = d;
                best = agent;
            }
        }
        return best;
    }

    private void DecideCompanion(EcosystemSample sample)
    {
        AnimalEcosystemScenario scenario = AnimalEcosystemDemoSpawner.CurrentScenario;
        AnimalEcosystemDemoAgent predator = FindNearestPredator();

        // Resolve the owner first (nearest player) so the warn check below can use it.
        Transform nearestOwner = FindNearestPlayer();
        if (nearestOwner != null)
            player = nearestOwner;

        // Only warn when a predator is genuinely close to the dog OR its owner.
        // (Previously this fired at 58m — the whole map — so with the default Threat
        // scenario + two tigers the dog warned constantly and never followed.)
        const float WarnRadius = 16f;
        bool predatorNearDog   = predator != null && Vector3.Distance(transform.position, predator.transform.position) < WarnRadius;
        bool predatorNearOwner = predator != null && player != null && Vector3.Distance(player.position, predator.transform.position) < WarnRadius;
        if (predator != null && (predatorNearDog || predatorNearOwner))
        {
            state = AnimalState.Warn;
            running = false;
            destination = transform.position;
            threatFocusPoint = predator.transform.position;
            stateUntil = Time.time + 1.0f;
            fear = Mathf.MoveTowards(fear, 0.55f, DecisionInterval);
            decisionReason = $"predator {Vector3.Distance(transform.position, predator.transform.position):0}m";
            targetLabel = "predator";
            decisionLabel = $"Warn — {decisionReason}";
            return;
        }

        fear = Mathf.MoveTowards(fear, sample.Storm * 0.2f, DecisionInterval * 0.6f);

        float playerDistance = player != null ? Vector3.Distance(transform.position, player.position) : float.PositiveInfinity;
        if (player != null && playerDistance > 4.5f)
        {
            state = AnimalState.Follow;
            running = playerDistance > 7f;
            destination = PickNearWalkablePoint(player.position, 2.8f);
            stateUntil = Time.time + 0.9f;
            decisionReason = "follow";
            targetLabel = "player";
            decisionLabel = $"{state} | follow player";
            return;
        }

        // Close to player: circle around with playful motion instead of standing still
        if (player != null && playerDistance > 1.6f && Random.value < 0.65f)
        {
            Vector3 toAnimal = transform.position - player.position;
            toAnimal.y = 0f;
            if (toAnimal.sqrMagnitude < 0.05f)
                toAnimal = Vector3.forward;
            toAnimal.Normalize();

            float circleAngle = Random.Range(60f, 120f) * (Random.value < 0.5f ? -1f : 1f);
            Vector3 nextDir = Quaternion.AngleAxis(circleAngle, Vector3.up) * toAnimal;
            Vector3 target = player.position + nextDir * Random.Range(2.4f, 3.6f);
            destination = PickNearWalkablePoint(target, 1.2f);
            state = AnimalState.Wander;
            running = Random.value < 0.35f;
            stateUntil = Time.time + Random.Range(0.7f, 1.3f);
            decisionReason = running ? "play" : "circle";
            targetLabel = "player";
            decisionLabel = $"{state} | {decisionReason} player";
            return;
        }

        state = AnimalState.Idle;
        running = false;
        destination = transform.position;
        stateUntil = Time.time + Random.Range(0.6f, 1.2f);
        decisionReason = "stay";
        targetLabel = "player";
        decisionLabel = $"{state} | stay near player";
    }

    private UtilityChoice ChooseUtility(EcosystemSample sample, float playerDistance, AnimalEcosystemDemoAgent nearestPrey)
    {
        UtilityChoice best = new(AnimalState.Wander, 0.12f);
        Consider(ref best, AnimalState.Idle, 0.18f + Random.value * 0.08f - fear * 0.22f);

        float grazerBias = role == AnimalEcosystemRole.Grazer ? 0.62f : role == AnimalEcosystemRole.Skittish ? 0.36f : 0.08f;
        Consider(ref best, AnimalState.Graze, grazerBias + sample.Moisture * 0.08f - fear * 0.9f - sample.Storm * 0.45f);

        float wanderBias = role == AnimalEcosystemRole.Wanderer ? 0.5f : role == AnimalEcosystemRole.Predator ? 0.28f : 0.34f;
        Consider(ref best, AnimalState.Wander, wanderBias - fear * 0.28f + Random.value * 0.08f);

        if (role == AnimalEcosystemRole.Companion)
        {
            float follow = playerDistance > 7f ? 0.82f : playerDistance > 3.4f ? 0.45f : 0.12f;
            Consider(ref best, AnimalState.Follow, follow - fear * 0.25f);
            Consider(ref best, AnimalState.Inspect, 0.32f - fear * 0.25f + Random.value * 0.1f);
        }

        if (role == AnimalEcosystemRole.Predator && nearestPrey != null)
        {
            float preyDistance = Vector3.Distance(transform.position, nearestPrey.transform.position);
            Consider(ref best, AnimalState.Stalk, 0.88f * (1f - Mathf.Clamp01(preyDistance / senseRadius)) + 0.38f);
        }

        if (role == AnimalEcosystemRole.Predator && playerDistance < senseRadius * 0.82f)
        {
            float playerSignal = 1f - Mathf.Clamp01(playerDistance / (senseRadius * 0.82f));
            Consider(ref best, AnimalState.Stalk, 0.48f + playerSignal * 0.32f);
        }

        float skittishPlayer = role == AnimalEcosystemRole.Skittish && playerDistance < fleeRadius ? 1f - Mathf.Clamp01(playerDistance / fleeRadius) : 0f;
        Consider(ref best, AnimalState.Shelter, sample.Storm * (1f - sample.Shelter) * (role == AnimalEcosystemRole.Predator ? 0.42f : 0.95f));
        if (role != AnimalEcosystemRole.Predator)
            Consider(ref best, AnimalState.Flee, Mathf.Max(fear, skittishPlayer) + sample.Rift * 0.28f);
        return best;
    }

    private void ApplyChoice(UtilityChoice choice, Vector3 threat, AnimalEcosystemDemoAgent nearestPrey)
    {
        state = choice.State;
        switch (choice.State)
        {
            case AnimalState.Flee:
                running = true;
                stateUntil = Time.time + Random.Range(2.2f, 4.2f);
                Vector3 away = (transform.position - threat).normalized;
                if (away.sqrMagnitude < 0.05f)
                    away = (transform.position - home).normalized;
                if (away.sqrMagnitude < 0.05f)
                    away = Random.insideUnitSphere;
                away.y = 0f;
                destination = PickDirectionalWalkablePoint(away.normalized, Random.Range(7f, 12f));
                break;
            case AnimalState.Shelter:
                running = true;
                stateUntil = Time.time + Random.Range(3f, 5f);
                destination = PickShelterPoint();
                break;
            case AnimalState.Graze:
                running = false;
                idleUntil = Time.time + Random.Range(2.5f, 5.5f);
                stateUntil = idleUntil;
                destination = transform.position;
                break;
            case AnimalState.Follow:
                running = true;
                destination = player != null ? PickNearWalkablePoint(player.position, 2.4f) : PickHomePoint();
                stateUntil = Time.time + 2.5f;
                break;
            case AnimalState.Inspect:
                running = false;
                destination = player != null ? PickNearWalkablePoint(player.position, 2.8f) : PickHomePoint();
                stateUntil = Time.time + Random.Range(1.8f, 3.2f);
                break;
            case AnimalState.Stalk:
                Vector3 target = SelectPredatorTarget(nearestPrey);
                float targetDistance = Vector3.Distance(transform.position, target);
                running = targetDistance > 6f;
                destination = PickNearWalkablePoint(target, targetDistance > 5f ? 1.2f : 3.2f);
                stateUntil = Time.time + Random.Range(2f, 4f);
                break;
            case AnimalState.Idle:
                running = false;
                idleUntil = Time.time + Random.Range(1.5f, 4f);
                stateUntil = idleUntil;
                destination = transform.position;
                break;
            default:
                running = false;
                stateUntil = Time.time + Random.Range(2.5f, 5.5f);
                destination = PickHomePoint();
                break;
        }
    }

    private readonly struct UtilityChoice
    {
        public readonly AnimalState State;
        public readonly float Score;

        public UtilityChoice(AnimalState state, float score)
        {
            State = state;
            Score = score;
        }
    }

    private static void Consider(ref UtilityChoice best, AnimalState state, float score)
    {
        if (score > best.Score)
            best = new UtilityChoice(state, score);
    }

    private void Move()
    {
        if (TryMoveWithNavigator())
            return;

        SetImportedMoverEnabled(true);

        if (state == AnimalState.Idle || state == AnimalState.Graze || state == AnimalState.Alert || state == AnimalState.Warn || Time.time < idleUntil)
        {
            Vector3 lookTarget = state == AnimalState.Warn ? threatFocusPoint : transform.position + transform.forward * 2f;
            SendMovement(Vector2.zero, lookTarget, false);
            lastPosition = transform.position;
            return;
        }

        Vector3 toDestination = destination - transform.position;
        toDestination.y = 0f;
        if (toDestination.magnitude <= ArriveDistance)
        {
            SendMovement(Vector2.zero, transform.position + transform.forward * 2f, false);
            lastPosition = transform.position;
            return;
        }

        Vector3 desired = TerrainAwareDirection(toDestination.normalized);
        if (desired.sqrMagnitude < 0.05f)
        {
            stuckTime += Time.deltaTime;
            if (stuckTime > 0.75f)
            {
                destination = PickHomePoint();
                stuckTime = 0f;
            }

            SendMovement(Vector2.zero, transform.position + transform.forward * 2f, false);
            lastPosition = transform.position;
            return;
        }

        float speedBlend = Mathf.Clamp01(running ? runSpeedBias : walkSpeedBias);
        currentAxis = Vector3.MoveTowards(currentAxis, desired * speedBlend, Time.deltaTime * 2.8f);
        SendMovement(Vector2.up * Mathf.Clamp01(currentAxis.magnitude), transform.position + desired * 4f, running);
        UpdateStuckMonitor();
    }

    private bool TryMoveWithNavigator()
    {
        if (navigator == null || !navigator.CanUseNavigation)
            return false;

        SetImportedMoverEnabled(false);

        if (state == AnimalState.Idle || state == AnimalState.Graze || state == AnimalState.Alert || state == AnimalState.Warn || Time.time < idleUntil || DistanceToDestination() <= ArriveDistance)
        {
            navigator.Stop();
            Vector3 lookTarget = state == AnimalState.Warn ? threatFocusPoint : transform.position + transform.forward * 2f;
            RotateToward(lookTarget, 180f);
            navigator.UpdateAnimator(animator, false);
            lastPosition = transform.position;
            return true;
        }

        float walkSpeed = Mathf.Lerp(1.1f, 2.1f, Mathf.Clamp01(walkSpeedBias));
        float runSpeed = Mathf.Lerp(3.0f, 5.4f, Mathf.Clamp01(runSpeedBias));
        if (!navigator.TrySetDestination(destination, running, walkSpeed, runSpeed))
        {
            SetImportedMoverEnabled(true);
            return false;
        }

        navigator.UpdateAnimator(animator, running);
        UpdateStuckMonitor();
        return true;
    }

    private void SendMovement(Vector2 axis, Vector3 lookTarget, bool isRun)
    {
        if (mover != null)
        {
            if (axis.sqrMagnitude < 0.01f)
            {
                Vector3 face = lookTarget - transform.position;
                face.y = 0f;
                if (face.sqrMagnitude > 0.08f)
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(face), 180f * Time.deltaTime);
            }

            mover.SetInput(axis, lookTarget, isRun, false);
            return;
        }

        if (axis.sqrMagnitude < 0.01f)
        {
            SetAnimator(false, false);
            return;
        }

        Vector3 forward = (lookTarget - transform.position);
        forward.y = 0f;
        if (forward.sqrMagnitude > 0.05f)
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(forward), 130f * Time.deltaTime);
        transform.position = Grounded(transform.position + transform.forward * (isRun ? 3.5f : 1.2f) * Time.deltaTime);
        SetAnimator(true, isRun);
    }

    private void SetImportedMoverEnabled(bool enabled)
    {
        if (mover == null || mover.enabled == enabled)
            return;

        if (!enabled)
            mover.SetInput(Vector2.zero, transform.position + transform.forward * 2f, false, false);
        mover.enabled = enabled;
    }

    private void RotateToward(Vector3 lookTarget, float degreesPerSecond)
    {
        Vector3 face = lookTarget - transform.position;
        face.y = 0f;
        if (face.sqrMagnitude > 0.08f)
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(face), degreesPerSecond * Time.deltaTime);
    }

    // Previously emitted expanding sound-propagation rings on panic/stalk transitions, but
    // with a whole herd moving they read as constant visual noise rather than a useful cue,
    // so they're disabled. (The scanner still emits its own localized ping ring.) Kept as a
    // no-op so the state machine's transition hook stays intact and can be re-enabled later.
    private void EmitVisualOnTransition(AnimalState before, AnimalState after)
    {
    }

    private void EmitMovementHaptics()
    {
        if (player == null || Time.time < nextFootstepPulseTime)
            return;

        bool meaningfulMotion = state == AnimalState.Flee || state == AnimalState.Stalk || role == AnimalEcosystemRole.Predator;
        if (!meaningfulMotion)
            return;

        float distance = Vector3.Distance(transform.position, player.position);
        float radius = role == AnimalEcosystemRole.Predator ? 18f : 10f;
        if (distance > radius)
            return;

        nextFootstepPulseTime = Time.time + (running ? 0.38f : 0.62f);
        Vector3 localDirection = player.InverseTransformDirection(transform.position - player.position);
        localDirection.y = 0f;
        if (localDirection.sqrMagnitude > 0.01f)
            localDirection.Normalize();

        float proximity = 1f - Mathf.Clamp01(distance / radius);
        float amplitude = Mathf.Clamp01(proximity * (role == AnimalEcosystemRole.Predator ? 0.82f : 0.45f));
        ResonanceHapticPattern pattern = role == AnimalEcosystemRole.Predator ? ResonanceHapticPattern.Jitter : ResonanceHapticPattern.Pulse;
        float frequency = role == AnimalEcosystemRole.Predator ? 42f : 26f;
        ResonanceHapticSemantic semantic = role == AnimalEcosystemRole.Predator
            ? ResonanceHapticSemantic.Predator
            : ResonanceHapticSemantic.AnimalPanic;
        int priority = role == AnimalEcosystemRole.Predator ? 75 : 45;

        ResonanceHapticBridge.Emit(new ResonanceHapticEvent(
            semantic,
            pattern,
            amplitude,
            frequency,
            0.18f,
            priority,
            proximity,
            localDirection,
            true));
    }

    private void SetAnimator(bool moving, bool isRun)
    {
        if (animator == null)
            return;

        animator.SetFloat("Vert", moving ? 1f : 0f);
        animator.SetFloat("State", isRun ? 1f : 0f);
    }

    private float ThreatScore(out Vector3 threatPosition)
    {
        threatPosition = Vector3.zero;
        float best = 0f;

        if (role != AnimalEcosystemRole.Predator)
        {
            AnimalEcosystemDemoAgent predator = FindNearestPredator();
            if (predator != null)
            {
                float distance = Vector3.Distance(transform.position, predator.transform.position);
                float score = 1f - Mathf.Clamp01(distance / fleeRadius);
                if (score > best)
                {
                    best = score;
                    threatPosition = predator.transform.position;
                }
            }
        }

        if (role == AnimalEcosystemRole.Skittish && player != null)
        {
            float distance = Vector3.Distance(transform.position, player.position);
            float score = 0.72f * (1f - Mathf.Clamp01(distance / fleeRadius));
            if (score > best)
            {
                best = score;
                threatPosition = player.position;
            }
        }

        ResonanceSource rift = FindNearestRift();
        if (rift != null)
        {
            float distance = Vector3.Distance(transform.position, rift.transform.position);
            float score = 0.82f * (1f - Mathf.Clamp01(distance / senseRadius));
            if (score > best)
            {
                best = score;
                threatPosition = rift.transform.position;
            }
        }

        return best;
    }

    private Vector3 PickShelterPoint()
    {
        Vector3 best = PickHomePoint();
        float bestShelter = EcosystemEnvironmentField.Sample(best).Shelter - Vector3.Distance(transform.position, best) * 0.015f;
        for (int i = 0; i < 14; i++)
        {
            Vector2 circle = Random.insideUnitCircle * homeRadius;
            Vector3 candidate = Grounded(home + new Vector3(circle.x, 0f, circle.y));
            float score = EcosystemEnvironmentField.Sample(candidate).Shelter - Vector3.Distance(transform.position, candidate) * 0.015f;
            if (score > bestShelter)
            {
                bestShelter = score;
                best = candidate;
            }
        }

        return best;
    }

    private Vector3 SelectPredatorTarget(AnimalEcosystemDemoAgent nearestPrey)
    {
        if (nearestPrey != null)
        {
            if (player == null)
                return nearestPrey.transform.position;

            float preyDistance = Vector3.Distance(transform.position, nearestPrey.transform.position);
            float playerDistance = Vector3.Distance(transform.position, player.position);
            return playerDistance < preyDistance * 0.72f ? player.position : nearestPrey.transform.position;
        }

        return player != null ? player.position : PickHomePoint();
    }

    private Vector3 PredictPreyIntercept(AnimalEcosystemDemoAgent prey, float distance)
    {
        Vector3 preyVelocity = (prey.transform.position - prey.lastPosition) / Mathf.Max(Time.deltaTime, 0.02f);
        preyVelocity.y = 0f;
        float leadTime = Mathf.Clamp(distance / 12f, 0.15f, 1.2f);
        Vector3 direct = prey.transform.position + preyVelocity * leadTime;
        Vector3 toPrey = prey.transform.position - transform.position;
        toPrey.y = 0f;
        Vector3 flank = toPrey.sqrMagnitude > 0.1f ? Vector3.Cross(Vector3.up, toPrey.normalized) : transform.right;
        return direct + flank * Mathf.Sin(Time.time * 0.7f) * 2.4f;
    }

    private Vector3 PredatorPursuitPoint(AnimalEcosystemDemoAgent prey, float distance)
    {
        Vector3 toPrey = prey.transform.position - transform.position;
        toPrey.y = 0f;
        Vector3 approach = toPrey.sqrMagnitude > 0.1f ? toPrey.normalized : transform.forward;
        Vector3 flank = Vector3.Cross(Vector3.up, approach);

        if (distance <= PredatorStrikeDistance * 1.35f)
            return prey.transform.position - approach * PredatorStrikeDistance + flank * Mathf.Sin(Time.time * 1.35f) * 1.8f;

        return PredictPreyIntercept(prey, distance) - approach * 1.8f;
    }

    private Vector3 PickPatrolPoint()
    {
        Vector3 towardThreat = threatFocusPoint - home;
        towardThreat.y = 0f;
        if (towardThreat.sqrMagnitude < 0.1f)
            towardThreat = transform.forward;
        towardThreat.Normalize();

        Vector3 side = Vector3.Cross(Vector3.up, towardThreat);
        Vector3 candidate = home
            + towardThreat * Random.Range(-4f, 8f)
            + side * Random.Range(-homeRadius * 0.55f, homeRadius * 0.55f);
        return PickNearWalkablePoint(candidate, 4f);
    }

    private Vector3 PickDirectionalWalkablePoint(Vector3 direction, float distance)
    {
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.05f)
            direction = Random.insideUnitSphere;
        direction.y = 0f;
        direction.Normalize();

        for (int i = 0; i < 8; i++)
        {
            float angle = i == 0 ? 0f : Random.Range(-65f, 65f);
            Vector3 candidateDirection = Quaternion.AngleAxis(angle, Vector3.up) * direction;
            Vector3 candidate = transform.position + candidateDirection * Random.Range(distance * 0.7f, distance * 1.2f);
            if (TryGrounded(candidate, out Vector3 grounded, out _))
                return grounded;
        }

        return PickHomePoint();
    }

    private Vector3 PickNearWalkablePoint(Vector3 center, float radius)
    {
        for (int i = 0; i < 10; i++)
        {
            Vector2 circle = Random.insideUnitCircle * radius;
            Vector3 candidate = center + new Vector3(circle.x, 0f, circle.y);
            if (TryGrounded(candidate, out Vector3 grounded, out _))
                return grounded;
        }

        return Grounded(center);
    }

    private Transform FindNearestPlayer()
    {
        PlayerMovement[] players = FindObjectsByType<PlayerMovement>(FindObjectsSortMode.None);
        Transform nearest = null;
        float nearestDist = float.PositiveInfinity;
        for (int i = 0; i < players.Length; i++)
        {
            if (players[i] == null)
                continue;
            float dist = Vector3.Distance(transform.position, players[i].transform.position);
            if (dist < nearestDist)
            {
                nearestDist = dist;
                nearest = players[i].transform;
            }
        }
        return nearest;
    }

    private AnimalEcosystemDemoAgent FindNearestPrey()
    {
        AnimalEcosystemDemoAgent best = null;
        float bestDistance = float.PositiveInfinity;
        for (int i = 0; i < Agents.Count; i++)
        {
            AnimalEcosystemDemoAgent agent = Agents[i];
            if (agent == null || agent == this || agent.role == AnimalEcosystemRole.Predator || agent.role == AnimalEcosystemRole.Companion)
                continue;

            float distance = Vector3.Distance(transform.position, agent.transform.position);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = agent;
            }
        }

        return best;
    }

    private AnimalEcosystemDemoAgent FindNearestPredator()
    {
        AnimalEcosystemDemoAgent best = null;
        float bestDistance = float.PositiveInfinity;
        for (int i = 0; i < Agents.Count; i++)
        {
            AnimalEcosystemDemoAgent agent = Agents[i];
            if (agent == null || agent == this || agent.role != AnimalEcosystemRole.Predator)
                continue;

            float distance = Vector3.Distance(transform.position, agent.transform.position);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = agent;
            }
        }

        return best;
    }

    private ResonanceSource FindNearestRift()
    {
        ResonanceSource[] sources = FindObjectsByType<ResonanceSource>(FindObjectsSortMode.None);
        ResonanceSource best = null;
        float bestDistance = float.PositiveInfinity;
        for (int i = 0; i < sources.Length; i++)
        {
            ResonanceSource source = sources[i];
            if (source == null || source.Recovered || source.MaterialKind != ResonanceMaterialKind.UnstableRift)
                continue;

            float distance = Vector3.Distance(transform.position, source.transform.position);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = source;
            }
        }

        return best;
    }

    private Vector3 PickHomePoint()
    {
        for (int i = 0; i < 16; i++)
        {
            Vector2 circle = Random.insideUnitCircle * homeRadius;
            Vector3 candidate = home + new Vector3(circle.x, 0f, circle.y);
            if (TryGrounded(candidate, out Vector3 grounded, out _) && Mathf.Abs(grounded.y - home.y) < 4f)
                return grounded;
        }

        return Grounded(home);
    }

    private Vector3 TerrainAwareDirection(Vector3 preferred)
    {
        float[] angles = { 0f, -25f, 25f, -55f, 55f, -90f, 90f, 135f, -135f };
        Vector3 best = Vector3.zero;
        float bestScore = float.NegativeInfinity;
        float probeDistance = running ? 2.8f : 1.9f;

        for (int i = 0; i < angles.Length; i++)
        {
            Vector3 direction = Quaternion.AngleAxis(angles[i], Vector3.up) * preferred;
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.05f)
                continue;
            direction.Normalize();

            if (!IsWalkableAhead(direction, probeDistance, out float slopeScore))
                continue;

            float obstaclePenalty = ObstaclePenalty(direction, probeDistance);
            float homePenalty = Mathf.Clamp01(Vector3.Distance(transform.position + direction * probeDistance, home) / (homeRadius * 1.7f)) * 0.28f;
            float score = Vector3.Dot(preferred, direction) + slopeScore - obstaclePenalty - homePenalty;
            if (score > bestScore)
            {
                bestScore = score;
                best = direction;
            }
        }

        return best;
    }

    private bool IsWalkableAhead(Vector3 direction, float distance, out float slopeScore)
    {
        slopeScore = 0f;
        Vector3 probe = transform.position + direction * distance + Vector3.up * 5f;
        if (!Physics.Raycast(probe, Vector3.down, out RaycastHit groundHit, 11f, ~0, QueryTriggerInteraction.Ignore))
            return false;

        if (groundHit.normal.y < 0.62f)
            return false;

        if (Mathf.Abs(groundHit.point.y - transform.position.y) > 2.4f)
            return false;

        if (IsAnimalBlocked(groundHit.collider))
            return false;

        Vector3 obstacleOrigin = transform.position + Vector3.up * 0.75f;
        if (Physics.Raycast(obstacleOrigin, direction, out RaycastHit obstacleHit, distance * 0.85f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (obstacleHit.collider != null && obstacleHit.collider.transform != transform && obstacleHit.normal.y < 0.45f)
                return false;
        }

        slopeScore = Mathf.InverseLerp(0.58f, 1f, groundHit.normal.y) * 0.25f;
        return true;
    }

    private float ObstaclePenalty(Vector3 direction, float distance)
    {
        Vector3 origin = transform.position + Vector3.up * 0.65f;
        if (Physics.Raycast(origin, direction, out RaycastHit hit, distance, ~0, QueryTriggerInteraction.Ignore))
            return hit.normal.y < 0.45f ? 0.85f : 0.2f;

        return 0f;
    }

    private void UpdateStuckMonitor()
    {
        float moved = Vector3.Distance(transform.position, lastPosition);
        if (moved < 0.025f && DistanceToDestination() > ArriveDistance * 1.5f)
            stuckTime += Time.deltaTime;
        else
            stuckTime = Mathf.Max(0f, stuckTime - Time.deltaTime * 1.6f);

        if (stuckTime > 0.9f)
        {
            // Pick a random lateral dash direction (perpendicular to current facing,
            // randomly chosen +/-). This breaks corner/edge sticking that simply
            // re-picking home cannot solve when home is also blocked.
            Vector3 lateral = Vector3.Cross(Vector3.up, transform.forward).normalized
                              * (Random.value < 0.5f ? 1f : -1f);
            Vector3 dashTarget = transform.position + lateral * Random.Range(3f, 6f)
                                                       + transform.forward * Random.Range(-1.5f, 1.5f);
            // Snap to walkable point if we can; otherwise just commit to the offset.
            if (TryGrounded(dashTarget, out Vector3 grounded, out _))
                destination = grounded;
            else
                destination = dashTarget;

            stuckTime    = 0f;
            stateUntil   = Time.time + 1.5f;   // hold the new destination briefly
            running      = true;
        }

        lastPosition = transform.position;
    }

    private float DistanceToDestination()
    {
        Vector3 delta = destination - transform.position;
        delta.y = 0f;
        return delta.magnitude;
    }

    private static Vector3 Grounded(Vector3 position)
    {
        if (TryGrounded(position, out Vector3 grounded, out _))
            return grounded;

        return position;
    }

    private static Vector3 ProjectNavigationPoint(Vector3 position, float radius)
    {
        if (AnimalPathNavigator.TrySamplePosition(position, radius, out Vector3 navPosition)
            && TryGrounded(navPosition, out Vector3 projected, out _))
            return projected;

        return Grounded(position);
    }

    private static bool TryGrounded(Vector3 position, out Vector3 grounded, out Vector3 normal)
    {
        Vector3 start = position + Vector3.up * 18f;
        RaycastHit[] hits = Physics.RaycastAll(start, Vector3.down, 44f, ~0, QueryTriggerInteraction.Ignore);
        float bestDistance = float.PositiveInfinity;
        bool found = false;
        grounded = position;
        normal = Vector3.up;

        for (int i = 0; i < hits.Length; i++)
        {
            RaycastHit hit = hits[i];
            if (hit.collider == null || hit.distance >= bestDistance)
                continue;
            if (ShouldIgnoreGroundProbe(hit.collider))
                continue;
            if (hit.normal.y < 0.62f)
                continue;

            bestDistance = hit.distance;
            grounded = hit.point + Vector3.up * 0.06f;
            normal = hit.normal;
            found = true;
        }

        return found;
    }

    private static bool IsWaterLike(Collider collider)
    {
        if (collider == null)
            return false;

        Renderer renderer = collider.GetComponentInParent<Renderer>();
        string text = collider.name.ToLowerInvariant();
        if (renderer != null)
        {
            text += " " + renderer.name.ToLowerInvariant();
            if (renderer.sharedMaterial != null)
                text += " " + renderer.sharedMaterial.name.ToLowerInvariant();
        }

        return text.Contains("water") || text.Contains("pond") || text.Contains("river");
    }

    private static bool IsAnimalBlocked(Collider collider)
    {
        if (collider == null)
            return false;

        if (IsWaterLike(collider))
            return true;

        string text = collider.name.ToLowerInvariant();
        Renderer renderer = collider.GetComponentInParent<Renderer>();
        if (renderer != null)
            text += " " + renderer.name.ToLowerInvariant();

        Transform current = collider.transform.parent;
        int depth = 0;
        while (current != null && depth < 4)
        {
            text += " " + current.name.ToLowerInvariant();
            current = current.parent;
            depth++;
        }

        return text.Contains("cliff")
            || text.Contains("boulder")
            || text.Contains("rock_big")
            || text.Contains("rock_medium")
            || text.Contains("stone_big")
            || text.Contains("stone_medium");
    }

    private static bool ShouldIgnoreGroundProbe(Collider collider)
    {
        if (collider == null)
            return true;
        if (collider.GetComponentInParent<AnimalEcosystemDemoAgent>() != null)
            return true;
        if (IsAnimalBlocked(collider))
            return true;

        string text = collider.name.ToLowerInvariant();
        Renderer renderer = collider.GetComponentInParent<Renderer>();
        if (renderer != null)
        {
            text += " " + renderer.name.ToLowerInvariant();
            if (renderer.sharedMaterial != null)
                text += " " + renderer.sharedMaterial.name.ToLowerInvariant();
        }

        return text.Contains("tree")
            || text.Contains("bush")
            || text.Contains("grass")
            || text.Contains("flower")
            || text.Contains("leaf")
            || text.Contains("plant")
            || text.Contains("reed");
    }

    private bool HasLineOfSight(Transform target)
    {
        if (target == null)
            return false;

        Vector3 origin = transform.position + Vector3.up * 0.8f;
        Vector3 targetPoint = target.position + Vector3.up * 0.65f;
        Vector3 direction = targetPoint - origin;
        float distance = direction.magnitude;
        if (distance < 0.1f)
            return true;

        direction /= distance;
        RaycastHit[] hits = Physics.RaycastAll(origin, direction, distance, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hits.Length; i++)
        {
            Collider collider = hits[i].collider;
            if (collider == null)
                continue;

            if (collider.transform.IsChildOf(transform) || collider.transform.IsChildOf(target))
                continue;

            Renderer renderer = collider.GetComponentInParent<Renderer>();
            if (renderer == null)
                continue;

            string text = renderer.name.ToLowerInvariant();
            if (text.Contains("grass") || text.Contains("flower") || text.Contains("leaf"))
                continue;

            return false;
        }

        return true;
    }
}
