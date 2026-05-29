using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using ithappy.Animals_FREE;
using UnityEngine;

/// <summary>
/// Drive-based animal agent. Drop-in replacement for AnimalEcosystemDemoAgent.
///
/// Server runs the decision loop:
///   1. AnimalPerception.Build  — sense the world
///   2. brain.UpdateDrives      — integrate drive dynamics
///   3. brain.SelectBehavior    — demand-based action selection
///   4. brain.ComputeMotor      — produce MotorIntent for the chosen behaviour
///   5. actuator.Apply          — move transform + drive animator
///
/// Clients receive animator parameters via SyncVars; transform is replicated
/// by the existing NetworkTransform on the prefab.
///
/// Configure() has the same signature as AnimalEcosystemDemoAgent so the
/// spawner needs only a one-line change to use this class.
/// </summary>
public sealed class AnimalAgent : NetworkBehaviour
{
    // ── Static registry — used by AnimalPerception to find predators/prey ────
    private static readonly List<AnimalAgent> _all = new();
    public  static IReadOnlyList<AnimalAgent> All => _all;

    // ── SyncVars (server writes, clients read) ────────────────────────────────
    private readonly SyncVar<float>  _syncVert     = new();
    private readonly SyncVar<float>  _syncRunState = new();
    private readonly SyncVar<float>  _syncFear     = new();
    private readonly SyncVar<float>  _syncHunger   = new();
    private readonly SyncVar<string> _syncBehavior = new();

    // ── Public read-only surface (for scanner in Phase 3) ────────────────────
    public AnimalEcosystemRole Role           { get; private set; }
    public Vector3             Home           { get; private set; }
    public string              CurrentBehavior { get; private set; } = "Rest";
    public DriveState          CurrentDrives  { get; private set; }

    // Scanner-friendly properties (read from SyncVars on clients)
    public float  SyncFear     => _syncFear.Value;
    public float  SyncHunger   => _syncHunger.Value;
    public string SyncBehavior => _syncBehavior.Value;

    // ── Internal ──────────────────────────────────────────────────────────────
    private IAnimalBrain  brain;
    private AnimalActuator actuator;
    private Animator      animator;
    private MotorIntent   cachedIntent;
    private DriveState    drives;
    private float         nextDecisionTime;
    private string        prevBehavior = "";

    private const float DecisionInterval = 0.30f;

    // ── Unity lifecycle ───────────────────────────────────────────────────────

    private void Awake()
    {
        animator = GetComponent<Animator>();
        if (animator != null) animator.applyRootMotion = false;

        // The ithappy prefabs include a CreatureMover that applies its own physics.
        // Disable it so our direct transform movement is the sole driver of position.
        var mover = GetComponent<CreatureMover>();
        if (mover != null) mover.enabled = false;

        // Also disable any Rigidbody so physics doesn't fight direct transform writes.
        var rb = GetComponent<Rigidbody>();
        if (rb != null) rb.isKinematic = true;
    }

    private void OnEnable()
    {
        if (!_all.Contains(this)) _all.Add(this);
    }

    private void OnDisable() => _all.Remove(this);

    // ── Configuration ─────────────────────────────────────────────────────────

    /// Matches AnimalEcosystemDemoAgent.Configure signature so the spawner
    /// requires only a role-specific branch change.
    public void Configure(
        AnimalEcosystemRole role, Transform playerTransform,
        Vector3 homePosition, float radius)
    {
        Configure(role, playerTransform, homePosition, radius, "habitat", homePosition, homePosition);
    }

    public void Configure(
        AnimalEcosystemRole role, Transform playerTransform,
        Vector3 homePosition, float radius,
        string label, Vector3 shelterPos, Vector3 threatPos)
    {
        Role    = role;
        Home    = Grounded(homePosition);
        drives  = DriveState.Default;
        brain   = CreateBrain(role);
        actuator = new AnimalActuator(transform, animator);

        transform.position = Home;
        nextDecisionTime   = Time.time + Random.Range(0f, DecisionInterval);

        brain.OnInit(this, playerTransform);
    }

    // ── Update ────────────────────────────────────────────────────────────────

    private void Update()
    {
        // Clients: just sync animator from SyncVars; position handled by NetworkTransform.
        if (NetworkObject != null && IsSpawned && !IsServerInitialized)
        {
            if (animator != null)
            {
                animator.SetFloat("Vert",  _syncVert.Value);
                animator.SetFloat("State", _syncRunState.Value);
            }
            return;
        }

        // Server / offline: run the drive loop at decision tick rate.
        if (brain == null) return;

        bool doDecide = Time.time >= nextDecisionTime;
        if (doDecide)
        {
            nextDecisionTime = Time.time + DecisionInterval;

            AnimalPerception p = AnimalPerception.Build(this);
            drives         = DriveState.Clamp01(brain.UpdateDrives(in drives, in p, DecisionInterval));
            CurrentDrives  = drives;
            prevBehavior   = CurrentBehavior;
            CurrentBehavior = brain.SelectBehavior(in drives, in p, CurrentBehavior);
            cachedIntent   = brain.ComputeMotor(CurrentBehavior, in p);

            // Alarm: any prey that just started fleeing broadcasts to neighbours.
            bool isPrey = Role != AnimalEcosystemRole.Predator && Role != AnimalEcosystemRole.Companion;
            if (isPrey && IsFleeingBehavior(CurrentBehavior) && !IsFleeingBehavior(prevBehavior))
                AgentTelemetryBus.PublishAlarm(transform.position, GetInstanceID());

            // Push drive state to clients via SyncVars (Phase 3 scanner reads these).
            if (NetworkObject != null && IsSpawned)
            {
                _syncFear.Value     = drives.Fear;
                _syncHunger.Value   = drives.Hunger;
                _syncBehavior.Value = CurrentBehavior;
            }
        }

        // Emit ambient haptics toward nearby players based on drive state.
        EmitProximityHaptics();

        // Apply motor intent every frame.
        (float vert, float run) = actuator.Apply(in cachedIntent, Time.deltaTime);

        // Keep animator SyncVars current.
        if (NetworkObject != null && IsSpawned)
        {
            _syncVert.Value     = vert;
            _syncRunState.Value = run;
        }
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    // ── Haptic emission ───────────────────────────────────────────────────────

    private float _nextHapticTime;
    private const float HapticRadius   = 12f;
    private const float HapticInterval = 0.35f;

    private void EmitProximityHaptics()
    {
        if (Time.time < _nextHapticTime) return;
        _nextHapticTime = Time.time + HapticInterval;

        // Find nearest player; haptic intensity falls off with distance.
        PlayerMovement[] players = Object.FindObjectsByType<PlayerMovement>(FindObjectsSortMode.None);
        float bestDist = float.PositiveInfinity;
        foreach (PlayerMovement pm in players)
        {
            if (pm == null) continue;
            float d = Vector3.Distance(transform.position, pm.transform.position);
            if (d < bestDist) bestDist = d;
        }
        if (bestDist > HapticRadius) return;

        float proximity = 1f - Mathf.Clamp01(bestDist / HapticRadius);

        // Drive-mapped haptic signals:
        //   Fear  → back channel thrum   (frequency rises with fear)
        //   Hunger → chest gurgle        (low amplitude, slow)
        //   Excitement (dog) → chest pulse
        float fearAmp  = drives.Fear     * proximity * 0.55f;
        float hungAmp  = drives.Hunger   * proximity * 0.18f;
        float excAmp   = drives.Excitement * proximity * 0.45f;

        float fearFreq = 4f  + drives.Fear      * 14f;
        float hungFreq = 2f  + drives.Hunger    * 4f;
        float excFreq  = 3f  + drives.Excitement * 6f;

        // Only emit if amplitude is meaningful
        if (fearAmp  > 0.04f)
            ResonanceHapticBridge.Emit(new ResonanceHapticEvent(
                ResonanceHapticSemantic.AnimalPanic,
                ResonanceHapticPattern.Pulse, fearAmp, fearFreq, HapticInterval, 40, proximity));
        if (hungAmp  > 0.03f)
            ResonanceHapticBridge.Emit(new ResonanceHapticEvent(
                ResonanceHapticSemantic.Rain,        // low ambient channel
                ResonanceHapticPattern.Noise, hungAmp, hungFreq, HapticInterval, 5, proximity));
        if (excAmp   > 0.05f)
            ResonanceHapticBridge.Emit(new ResonanceHapticEvent(
                ResonanceHapticSemantic.AnimalPanic,
                ResonanceHapticPattern.Heartbeat, excAmp, excFreq, HapticInterval, 35, proximity));
    }

    private static bool IsFleeingBehavior(string b) =>
        b == "Flee" || b == "Burst";

    private static IAnimalBrain CreateBrain(AnimalEcosystemRole role) => role switch
    {
        AnimalEcosystemRole.Companion => new DogBrain(),
        AnimalEcosystemRole.Grazer   => new DeerBrain(),
        AnimalEcosystemRole.Skittish  => new ChickenBrain(),
        AnimalEcosystemRole.Predator  => new TigerBrain(),
        _                             => new DeerBrain()
    };

    private static Vector3 Grounded(Vector3 pos)
    {
        if (Physics.Raycast(pos + Vector3.up * 15f, Vector3.down, out RaycastHit hit,
                            30f, ~0, QueryTriggerInteraction.Ignore)
            && hit.normal.y >= 0.5f)
            return hit.point + Vector3.up * 0.06f;
        return pos;
    }

    // ── Debug overlay (mirrors old agent's showDebugLabel) ───────────────────

    [SerializeField] private bool showDebugLabel = false;

    private void OnGUI()
    {
        if (!showDebugLabel || Camera.main == null || brain == null) return;
        Vector3 screen = Camera.main.WorldToScreenPoint(transform.position + Vector3.up * 2.1f);
        if (screen.z <= 0f) return;
        if (Vector3.Distance(Camera.main.transform.position, transform.position) > 48f) return;

        Rect rect = new Rect(screen.x - 108f, Screen.height - screen.y - 10f, 216f, 28f);
        GUI.depth = 490;
        GUI.color = new Color(0f, 0f, 0f, 0.45f);
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = new Color(0.74f, 1f, 0.82f);
        GUI.Label(new Rect(rect.x + 5f, rect.y + 2f, rect.width - 10f, 22f), brain.DebugLabel);
    }
}
