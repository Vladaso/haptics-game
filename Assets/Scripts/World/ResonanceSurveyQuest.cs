using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// "Probe Calibration" — a short, optional, fully-LOCAL quest that gives the
/// resonance probe a purpose and rewards the player by revealing the islanders
/// on the map. Deterministic, intuitive, MP-safe (per-client, no shared state,
/// no required mode-switching, completing it never blocks the team's quests).
///
/// Two immersive calibration beats:
///   1. MINERAL channel — scan the three reference samples at the survey station
///      (Stable Stone, Living Root, Rich Crystal). Fixed positions → reliable.
///   2. BIO channel — scan a living creature. Your companion dog is right beside
///      you (it follows the local player), and any nearby animal also counts, so
///      this is guaranteed completable for every player.
///
/// On both: the probe is calibrated and the islanders + portal resolve on the map.
/// </summary>
public sealed class ResonanceSurveyQuest : MonoBehaviour
{
    public static ResonanceSurveyQuest Instance { get; private set; }

    /// True once calibration is complete — markers reveal the islanders.
    public static bool NpcsRevealed { get; private set; }

    public enum Stage { NotStarted, Mineral, Bio, Done }
    public Stage CurrentStage { get; private set; } = Stage.NotStarted;

    private const float ClassifyConfidence = 0.45f;
    private const float StartProximity     = 14f;
    private const float BioScanRange       = 13f;  // a creature this close counts as the bio target

    private bool _stoneDone, _rootDone, _crystalDone;
    private Transform _station;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void RegisterSceneHook() => SceneManager.sceneLoaded += OnSceneLoaded;

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!scene.IsValid()) return;
        string name = scene.name;
        if (string.IsNullOrEmpty(name) || !name.ToLowerInvariant().Contains("main")) return;
        if (Instance != null) return;

        NpcsRevealed = false;
        GameObject go = new GameObject("Probe Calibration Quest");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<ResonanceSurveyQuest>();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    // ── Auto-start near the station ────────────────────────────────────────────

    private void Update()
    {
        if (CurrentStage != Stage.NotStarted) return;

        if (_station == null)
        {
            var fs = FindFirstObjectByType<ResonanceFieldStation>();
            if (fs != null) _station = fs.transform;
        }

        Transform player = FindLocalPlayer();
        if (player == null) return;

        if (_station != null && Vector3.Distance(player.position, _station.position) <= StartProximity)
            Begin();
    }

    /// Fallback start trigger (called by the probe when raised).
    public void EnsureStarted()
    {
        if (CurrentStage == Stage.NotStarted) Begin();
    }

    private void Begin()
    {
        CurrentStage = Stage.Mineral;
        Toast("Probe Calibration — Mineral Channel",
              "Raise your probe (Q) and scan (LMB) the three glowing reference samples at the station — Stone, Root and Crystal — to calibrate the mineral channel.");
    }

    // ── Scan hook (mode-agnostic) ───────────────────────────────────────────────

    /// Called by ResonanceProbeController after every scan, in any mode.
    public void NotifyScan(ResonanceScanMode scanMode, ResonanceScanResult result)
    {
        if (CurrentStage == Stage.Mineral)
        {
            if (result == null || !result.HasHit || result.Profile == null) return;
            if (result.Confidence < ClassifyConfidence) return;

            bool changed = false;
            switch (result.Profile.Kind)
            {
                case ResonanceMaterialKind.StableStone:  if (!_stoneDone)   { _stoneDone   = true; changed = true; } break;
                case ResonanceMaterialKind.LivingRoot:   if (!_rootDone)    { _rootDone    = true; changed = true; } break;
                case ResonanceMaterialKind.RichCrystal:  if (!_crystalDone) { _crystalDone = true; changed = true; } break;
            }

            if (_stoneDone && _rootDone && _crystalDone)
            {
                CurrentStage = Stage.Bio;
                Toast("Probe Calibration — Bio Channel",
                      "Mineral channel locked. Now calibrate the bio channel: scan a living creature — your companion is right beside you.");
            }
            else if (changed)
            {
                Toast("Reference classified", ProgressText());
            }
            return;
        }

        if (CurrentStage == Stage.Bio)
        {
            // Any scan while a living creature is within range completes the bio beat.
            if (NearestAnimalWithin(BioScanRange))
                Solve();
        }
    }

    private string ProgressText() =>
        $"Stone {(_stoneDone ? "✓" : "–")}    Root {(_rootDone ? "✓" : "–")}    Crystal {(_crystalDone ? "✓" : "–")}";

    private static bool NearestAnimalWithin(float range)
    {
        Transform player = FindLocalPlayer();
        if (player == null) return false;
        var agents = FindObjectsByType<AnimalEcosystemDemoAgent>(FindObjectsSortMode.None);
        float r2 = range * range;
        foreach (var a in agents)
            if (a != null && (a.transform.position - player.position).sqrMagnitude <= r2)
                return true;
        return false;
    }

    // ── Completion ──────────────────────────────────────────────────────────────

    private void Solve()
    {
        if (CurrentStage == Stage.Done) return;
        CurrentStage = Stage.Done;
        NpcsRevealed = true;

        var npcMarkers = FindFirstObjectByType<NpcMinimapMarkers>();
        if (npcMarkers != null) npcMarkers.ForceRefresh();
        MarkPortal();

        Toast("Probe Calibrated",
              "Both channels locked — the islanders are now marked on your map, and the strongest resonance of all comes from the sealed portal. The wildlife flees that same instability; watch their flight.");
    }

    private void MarkPortal()
    {
        var system = MinimapWaypointSystem.Instance;
        if (system == null) return;
        GameObject portal = GameObject.Find("Portal");
        if (portal == null)
        {
            foreach (var t in FindObjectsByType<Transform>(FindObjectsSortMode.None))
                if (t.name.IndexOf("portal", System.StringComparison.OrdinalIgnoreCase) >= 0) { portal = t.gameObject; break; }
        }
        if (portal == null) return;

        system.AddWaypoint(new Waypoint(
            id: "survey_portal", target: portal.transform, icon: null,
            color: new Color(0.5f, 0.85f, 1f, 1f), label: "Portal", persistent: true));
    }

    // ── Helpers ─────────────────────────────────────────────────────────────────

    private static Transform FindLocalPlayer()
    {
        if (Camera.main != null) return Camera.main.transform.root;
        var pm = FindFirstObjectByType<PlayerMovement>();
        return pm != null ? pm.transform : null;
    }

    private static void Toast(string title, string body)
    {
        QuestToast.Instance?.ShowMessage(title, body);
    }

    // ── Styled objective banner ─────────────────────────────────────────────────

    private GUIStyle _headerStyle, _bodyStyle, _pipOn, _pipOff;
    private Texture2D _panelTex, _borderTex;

    private void EnsureStyles()
    {
        if (_panelTex != null) return;
        _panelTex  = SolidTex(new Color(0.055f, 0.045f, 0.02f, 0.92f));
        _borderTex = SolidTex(new Color(0.82f, 0.66f, 0.30f, 1f));
        _headerStyle = new GUIStyle { fontSize = 15, fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleLeft, normal = { textColor = new Color(0.96f, 0.82f, 0.42f) } };
        _bodyStyle = new GUIStyle { fontSize = 13, alignment = TextAnchor.MiddleLeft,
            normal = { textColor = new Color(0.90f, 0.90f, 0.84f) } };
        _pipOn  = new GUIStyle { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter,
            normal = { textColor = new Color(0.55f, 1f, 0.6f) } };
        _pipOff = new GUIStyle { fontSize = 13, alignment = TextAnchor.MiddleCenter,
            normal = { textColor = new Color(0.7f, 0.7f, 0.66f) } };
    }

    private static Texture2D SolidTex(Color c)
    {
        var t = new Texture2D(1, 1); t.SetPixel(0, 0, c); t.Apply(); return t;
    }

    private void OnGUI()
    {
        if (CurrentStage != Stage.Mineral && CurrentStage != Stage.Bio) return;
        EnsureStyles();

        // Top-LEFT, below the dev/server buttons. (It used to be top-centre, where it
        // overlapped the centred QuestToast announcement — this keeps the two separate:
        // the toast announces transitions, this banner is the persistent objective tracker.)
        float w = 430f, h = 64f;
        float x = 14f;
        float y = 120f;

        GUI.DrawTexture(new Rect(x, y, w, h), _panelTex);
        GUI.DrawTexture(new Rect(x, y, 4f, h), _borderTex);

        if (CurrentStage == Stage.Mineral)
        {
            GUI.Label(new Rect(x + 16f, y + 8f, w - 24f, 20f), "◈  PROBE CALIBRATION  ·  Mineral Channel", _headerStyle);
            GUI.Label(new Rect(x + 16f, y + 28f, w - 24f, 18f), "Raise probe (Q) · scan reference samples (LMB)", _bodyStyle);
            float px = x + 16f, py = y + 44f;
            DrawPip(ref px, py, "Stone",   _stoneDone);
            DrawPip(ref px, py, "Root",    _rootDone);
            DrawPip(ref px, py, "Crystal", _crystalDone);
        }
        else // Bio
        {
            GUI.Label(new Rect(x + 16f, y + 8f, w - 24f, 20f), "◈  PROBE CALIBRATION  ·  Bio Channel", _headerStyle);
            GUI.Label(new Rect(x + 16f, y + 28f, w - 24f, 18f), "Scan a living creature — your companion is right beside you.", _bodyStyle);
            GUI.Label(new Rect(x + 16f, y + 44f, w - 24f, 18f), "○ Scan any nearby animal (LMB)", _pipOff);
        }
    }

    private void DrawPip(ref float px, float py, string label, bool done)
    {
        GUI.Label(new Rect(px, py, 130f, 18f), (done ? "✓ " : "○ ") + label, done ? _pipOn : _pipOff);
        px += 130f;
    }
}
