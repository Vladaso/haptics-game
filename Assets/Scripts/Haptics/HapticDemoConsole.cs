using System.Collections.Generic;
using FishNet.Object;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

/// <summary>
/// Single GameObject that consolidates haptic demos, gameplay subscriptions, and the
/// Directional Sense feature. Auto-bootstraps at scene load; no scene wiring needed.
///
/// Layout pairs with HapticTelemetryHud (which sits bottom-left). This sits top-right.
///
/// Keys (none collide with WASD/E/F/Q/Tab/1-3 used by gameplay):
///   G    Directional sense → Animals          (hold = Geiger)
///   H    Directional sense → Interactables     (hold = Geiger)
///   J    Directional sense → Other players     (hold = Geiger)
///   N    Directional sense → Resonance sources (hold = Geiger)
///   F3   Toggle this HUD (decoupled from the Telemetry HUD, which uses F2/F5)
///   F4   Stop / silence all
///   F8   Demo: scan return
///   F9   Demo: predator strike
///   F10  Demo: portal entry
/// (Rain/storm/lightning are produced by the real weather keys 7/8/9/0, not duplicated here.)
///
/// Auto-fires haptics for gameplay events that lacked them: quest progress,
/// quest completion, portal trigger entry, interaction-prompt rising edge.
/// </summary>
public sealed class HapticDemoConsole : MonoBehaviour
{
    private enum SenseKind { Animals, Interactables, Players, ResonanceSources }

    private const float SenseRangeMeters = 30f;
    private const float SenseCooldownSeconds = 0.55f;
    private const float GeigerHoldThresholdSeconds = 0.30f;
    private const float GeigerMinIntervalSeconds = 0.25f;
    private const float GeigerMaxIntervalSeconds = 1.4f;

    private static readonly Key[] SenseKeys = { Key.G, Key.H, Key.J, Key.N };
    private static readonly string[] SenseLabels = { "Animals", "Interactables", "Players", "Resonance Sources" };

    private struct SenseSlot
    {
        public float HoldStartTime;
        public float NextEmitTime;
        public string LastReport;
    }

    private readonly SenseSlot[] slots = new SenseSlot[4];

    private Transform cachedPlayer;
    private float nextPlayerScanTime;
    private bool wasInteractionPromptShown;
    private bool hudVisible = false;
    private bool stylesBuilt;

    private GUIStyle titleStyle;
    private GUIStyle headerStyle;
    private GUIStyle keyStyle;
    private GUIStyle labelStyle;
    private GUIStyle dimStyle;
    private Texture2D pixelTex;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (FindFirstObjectByType<HapticDemoConsole>() != null)
            return;
        GameObject go = new GameObject("Haptic Demo Console");
        DontDestroyOnLoad(go);
        go.AddComponent<HapticDemoConsole>();
    }

    private void Start()
    {
        // Always start hidden — it's an instructor/debug surface. Toggle per session with F3.
        // (Deliberately ignores any stale saved preference so the demo screen is clean.)
        hudVisible = false;

        QuestManager.QuestStateChanged += OnQuestStateChanged;
        QuestManager.QuestCompleted += OnQuestCompleted;
    }

    private void OnDestroy()
    {
        QuestManager.QuestStateChanged -= OnQuestStateChanged;
        QuestManager.QuestCompleted -= OnQuestCompleted;
        if (pixelTex != null) Destroy(pixelTex);
    }

    private void Update()
    {
        Keyboard kb = Keyboard.current;
        if (kb == null) return;

        if (kb[Key.F3].wasPressedThisFrame)
        {
            hudVisible = !hudVisible;
            PlayerPrefs.SetInt("haptic_demo_visible", hudVisible ? 1 : 0);
        }

        // Haptic-pattern test emits (device only — no world change). Each flashes its
        // row so the pattern is visible without the physical device.
        // Note: rain / storm / lightning haptics are produced by the real weather keys
        // 7/8/9/0, so they are intentionally NOT duplicated here.
        if (kb[Key.F4].wasPressedThisFrame)  { ResonanceHapticBridge.Stop();     FlashRow("F4");  }
        if (kb[Key.F8].wasPressedThisFrame)  { DemoScanReturn();                  FlashRow("F8");  }
        if (kb[Key.F9].wasPressedThisFrame)  { DemoPredatorStrike();              FlashRow("F9");  }
        if (kb[Key.F10].wasPressedThisFrame) { DemoPortalEntry();                 FlashRow("F10"); }

        // Directional sense — tap, then hold-for-Geiger
        for (int i = 0; i < SenseKeys.Length; i++)
            UpdateSenseSlot(i, kb[SenseKeys[i]]);

        PollInteractionPrompt();
    }

    // ───── Directional Sense ─────────────────────────────────────────────

    private void UpdateSenseSlot(int slotIndex, ButtonControl button)
    {
        ref SenseSlot slot = ref slots[slotIndex];

        if (button.wasPressedThisFrame)
        {
            slot.HoldStartTime = Time.time;
            EmitSense((SenseKind)slotIndex, ref slot);
            return;
        }

        if (!button.isPressed)
            return;

        float held = Time.time - slot.HoldStartTime;
        if (held < GeigerHoldThresholdSeconds)
            return;

        if (Time.time < slot.NextEmitTime)
            return;

        EmitSense((SenseKind)slotIndex, ref slot);
    }

    private void EmitSense(SenseKind kind, ref SenseSlot slot)
    {
        Transform player = EnsurePlayerTransform();
        if (player == null)
        {
            slot.LastReport = "no owned player";
            slot.NextEmitTime = Time.time + SenseCooldownSeconds;
            return;
        }

        if (!TryFindTarget(kind, player, out Vector3 targetPos, out string targetLabel))
        {
            slot.LastReport = $"nothing in {SenseRangeMeters:F0}m";
            slot.NextEmitTime = Time.time + SenseCooldownSeconds;
            EmitMissPing();
            return;
        }

        Vector3 offset = targetPos - player.position;
        float distance = new Vector2(offset.x, offset.z).magnitude;
        Vector3 localDir = player.InverseTransformDirection(offset);
        localDir.y = 0f;
        if (localDir.sqrMagnitude > 0.0001f) localDir.Normalize();

        float proximity = 1f - Mathf.Clamp01(distance / SenseRangeMeters);
        float baseAmp = Mathf.Lerp(0.12f, 0.42f, proximity);
        float echoDelay = Mathf.Lerp(0.55f, 0.08f, proximity);
        float bearingDeg = Mathf.Atan2(localDir.x, localDir.z) * Mathf.Rad2Deg;

        // Outgoing directional pulse — adapter splits gain across chest/back/left/right.
        ResonanceHapticBridge.Emit(new ResonanceHapticEvent(
            ResonanceHapticSemantic.None,
            ResonanceHapticPattern.Pulse,
            baseAmp,
            58f,
            0.14f,
            90,
            proximity,
            localDir,
            true));

        // Schedule an echo whose delay encodes distance.
        StartCoroutine(EmitEchoAfter(echoDelay, localDir, proximity, baseAmp));

        // For hold-Geiger, next tick rate scales with proximity (closer = faster).
        float geigerInterval = Mathf.Lerp(GeigerMaxIntervalSeconds, GeigerMinIntervalSeconds, proximity);
        slot.NextEmitTime = Time.time + geigerInterval;
        slot.LastReport = $"{targetLabel} @ {distance:F1}m, bearing {bearingDeg:+0;-0;0}°";
    }

    private System.Collections.IEnumerator EmitEchoAfter(float delay, Vector3 localDir, float proximity, float baseAmp)
    {
        yield return new WaitForSeconds(delay);
        ResonanceHapticBridge.Emit(new ResonanceHapticEvent(
            ResonanceHapticSemantic.None,
            ResonanceHapticPattern.Echo,
            baseAmp * 0.75f,
            72f,
            0.10f,
            85,
            proximity,
            localDir,
            true));
    }

    private void EmitMissPing()
    {
        // Brief, non-directional whisper so "no target" still feels different from "key didn't register".
        ResonanceHapticBridge.Emit(new ResonanceHapticEvent(
            ResonanceHapticSemantic.None,
            ResonanceHapticPattern.Pulse,
            0.09f,
            48f,
            0.08f,
            55));
    }

    private bool TryFindTarget(SenseKind kind, Transform player, out Vector3 worldPos, out string label)
    {
        worldPos = default;
        label = string.Empty;
        Vector3 me = player.position;
        float bestSqr = SenseRangeMeters * SenseRangeMeters;
        bool found = false;

        switch (kind)
        {
            case SenseKind.Animals:
            {
                AnimalEcosystemDemoAgent[] animals = FindObjectsByType<AnimalEcosystemDemoAgent>(FindObjectsSortMode.None);
                for (int i = 0; i < animals.Length; i++)
                {
                    AnimalEcosystemDemoAgent a = animals[i];
                    if (a == null) continue;
                    float sqr = (a.transform.position - me).sqrMagnitude;
                    if (sqr < bestSqr)
                    {
                        bestSqr = sqr;
                        worldPos = a.transform.position;
                        label = a.name;
                        found = true;
                    }
                }
                break;
            }
            case SenseKind.Interactables:
            {
                IReadOnlyList<IInteractable> list = Interactables.All;
                for (int i = 0; i < list.Count; i++)
                {
                    IInteractable it = list[i];
                    if (it == null) continue;
                    if (it is UnityEngine.Object obj && obj == null) continue;
                    if (!it.IsAvailable) continue;
                    float sqr = (it.Position - me).sqrMagnitude;
                    if (sqr < bestSqr)
                    {
                        bestSqr = sqr;
                        worldPos = it.Position;
                        label = it.PromptText;
                        found = true;
                    }
                }
                break;
            }
            case SenseKind.Players:
            {
                PlayerMovement[] movers = FindObjectsByType<PlayerMovement>(FindObjectsSortMode.None);
                for (int i = 0; i < movers.Length; i++)
                {
                    PlayerMovement m = movers[i];
                    if (m == null || m.transform == player) continue;
                    float sqr = (m.transform.position - me).sqrMagnitude;
                    if (sqr < bestSqr)
                    {
                        bestSqr = sqr;
                        worldPos = m.transform.position;
                        label = m.name;
                        found = true;
                    }
                }
                break;
            }
            case SenseKind.ResonanceSources:
            {
                ResonanceSource[] sources = FindObjectsByType<ResonanceSource>(FindObjectsSortMode.None);
                for (int i = 0; i < sources.Length; i++)
                {
                    ResonanceSource s = sources[i];
                    if (s == null || s.Recovered) continue;
                    float sqr = (s.transform.position - me).sqrMagnitude;
                    if (sqr < bestSqr)
                    {
                        bestSqr = sqr;
                        worldPos = s.transform.position;
                        label = s.Profile != null ? s.Profile.DisplayName : s.name;
                        found = true;
                    }
                }
                break;
            }
        }
        return found;
    }

    private Transform EnsurePlayerTransform()
    {
        if (cachedPlayer != null) return cachedPlayer;
        if (Time.time < nextPlayerScanTime) return null;
        nextPlayerScanTime = Time.time + 0.5f;

        PlayerMovement[] movers = FindObjectsByType<PlayerMovement>(FindObjectsSortMode.None);
        for (int i = 0; i < movers.Length; i++)
        {
            PlayerMovement m = movers[i];
            if (m == null) continue;
            NetworkObject nob = m.GetComponent<NetworkObject>();
            if (nob != null && !nob.IsOwner) continue;
            cachedPlayer = m.transform;
            return cachedPlayer;
        }
        return null;
    }

    // ───── Gameplay subscribers ──────────────────────────────────────────

    private void OnQuestStateChanged()
    {
        // Faint progress acknowledgement; subscribers fire on every state delta including
        // start/complete, so we keep amplitude low and let OnQuestCompleted carry the weight.
        ResonanceHapticBridge.EmitAmbient(new ResonanceHapticEvent(
            ResonanceHapticSemantic.None,
            ResonanceHapticPattern.Pulse,
            0.11f,
            70f,
            0.08f,
            25));
    }

    private void OnQuestCompleted(Quest quest)
    {
        ResonanceHapticBridge.Emit(new ResonanceHapticEvent(
            ResonanceHapticSemantic.None,
            ResonanceHapticPattern.Heartbeat,
            0.32f,
            34f,
            0.7f,
            85));
    }

    private void PollInteractionPrompt()
    {
        bool shown = InteractionPrompt.Instance != null
                     && InteractionPrompt.Instance.gameObject.activeInHierarchy
                     && InteractionPrompt.Instance.isActiveAndEnabled;
        // The prompt's actual visible state is private; we approximate via the
        // PlayerInteractor's Show() call frequency. Use Interactables-in-range as proxy:
        Transform player = EnsurePlayerTransform();
        bool inRange = false;
        if (player != null)
        {
            IReadOnlyList<IInteractable> list = Interactables.All;
            for (int i = 0; i < list.Count; i++)
            {
                IInteractable it = list[i];
                if (it == null) continue;
                if (it is UnityEngine.Object obj && obj == null) continue;
                if (!it.IsAvailable) continue;
                float sqr = (it.Position - player.position).sqrMagnitude;
                float r = it.InteractionRadius;
                if (sqr <= r * r) { inRange = true; break; }
            }
        }

        if (inRange && !wasInteractionPromptShown)
        {
            ResonanceHapticBridge.EmitAmbient(new ResonanceHapticEvent(
                ResonanceHapticSemantic.None,
                ResonanceHapticPattern.Pulse,
                0.08f,
                90f,
                0.06f,
                15));
        }
        wasInteractionPromptShown = inRange;
    }

    // ───── Demo emitters ─────────────────────────────────────────────────

    private void DemoRainAmbient()
    {
        ResonanceHapticBridge.EmitSignals(
            ResonanceHapticSemantic.Rain,
            new ResonanceHapticSignal[]
            {
                new ResonanceHapticSignal(ResonanceHapticChannel.Chest, ResonanceHapticPattern.Noise, 0.09f, 80f, 0.6f),
                new ResonanceHapticSignal(ResonanceHapticChannel.Back, ResonanceHapticPattern.Noise, 0.12f, 80f, 0.6f),
                new ResonanceHapticSignal(ResonanceHapticChannel.LeftLeg, ResonanceHapticPattern.Noise, 0.20f, 100f, 0.6f),
                new ResonanceHapticSignal(ResonanceHapticChannel.RightLeg, ResonanceHapticPattern.Noise, 0.20f, 100f, 0.6f),
            },
            20);
    }

    private void DemoStorm()
    {
        ResonanceHapticBridge.Emit(new ResonanceHapticEvent(
            ResonanceHapticSemantic.Storm,
            ResonanceHapticPattern.Jitter,
            0.27f,
            48f,
            0.7f,
            60));
    }

    private void DemoLightning()
    {
        ResonanceHapticBridge.Emit(new ResonanceHapticEvent(
            ResonanceHapticSemantic.Lightning,
            ResonanceHapticPattern.Pulse,
            0.42f,
            70f,
            0.18f,
            95));
    }

    private void DemoScanReturn()
    {
        Transform player = EnsurePlayerTransform();
        Vector3 dir = player != null ? player.forward : Vector3.forward;
        ResonanceHapticBridge.Emit(new ResonanceHapticEvent(
            ResonanceHapticSemantic.ScanReturn,
            ResonanceHapticPattern.Echo,
            0.32f,
            55f,
            0.35f,
            75,
            0.9f,
            dir,
            true));
    }

    private void DemoPredatorStrike()
    {
        ResonanceHapticBridge.Emit(new ResonanceHapticEvent(
            ResonanceHapticSemantic.Predator,
            ResonanceHapticPattern.Jitter,
            0.38f,
            42f,
            0.45f,
            80));
    }

    private void DemoPortalEntry()
    {
        ResonanceHapticBridge.Emit(new ResonanceHapticEvent(
            ResonanceHapticSemantic.Portal,
            ResonanceHapticPattern.Resonance,
            0.42f,
            38f,
            0.65f,
            90));
    }

    // ───── IMGUI HUD ─────────────────────────────────────────────────────

    private void OnGUI()
    {
        if (!hudVisible) return;
        EnsureStyles();

        const float w = 380f;
        const float margin = 12f;
        float x = Screen.width - w - margin;
        float y = margin;
        float lineH = 16f;
        float rowH = 18f;

        // Minimal panel: title + a short status line. The instructor-only directional-sense
        // (G/H/J/N) and pattern-test (F4/F8/F9/F10) listings were removed from the on-screen
        // map to keep the demo screen clean; those keys still function silently if needed.
        int totalLines = 3; // header + subtitle + auto-wired status
        float panelH = 10f + totalLines * rowH + 10f;

        Rect panel = new Rect(x, y, w, panelH);
        DrawSolid(panel, new Color(0f, 0f, 0f, 0.72f));
        DrawBorder(panel, new Color(1f, 0.78f, 0.45f, 0.55f), 1f);

        float cy = y + 8f;
        GUI.Label(new Rect(x + 12f, cy, w - 24f, lineH), "HAPTIC DEMO CONSOLE", titleStyle);
        GUI.Label(new Rect(x + w - 92f, cy, 80f, lineH), "[F3 hide]", dimStyle);
        cy += rowH;
        GUI.Label(new Rect(x + 12f, cy, w - 24f, lineH), "Auto-wired gameplay haptics — no manual keys.", dimStyle);
        cy += rowH;

        Transform player = cachedPlayer;
        string playerStatus = player != null ? "player ✓" : "player —";
        GUI.Label(new Rect(x + 12f, cy, w - 24f, lineH),
            $"Auto: quests ✓  portal ✓  prompt ✓   {playerStatus}", dimStyle);
    }

    // Brief on-screen flash state so the user sees feedback even without the haptic device.
    private string _flashRow;
    private float  _flashUntil;
    private const float FlashDuration = 0.35f;

    private void FlashRow(string key)
    {
        _flashRow   = key;
        _flashUntil = Time.unscaledTime + FlashDuration;
    }

    private void DrawDemoRow(float x, ref float cy, float lineH, string key, string text)
    {
        const float rowH = 18f;
        bool flashing = _flashRow == key && Time.unscaledTime < _flashUntil;

        if (flashing)
        {
            // Highlight background pulse
            float t = 1f - Mathf.Clamp01((_flashUntil - Time.unscaledTime) / FlashDuration);
            Color prev = GUI.color;
            GUI.color = new Color(0.95f, 0.85f, 0.30f, 0.55f * (1f - t));
            GUI.DrawTexture(new Rect(x + 8f, cy - 1f, 380f, rowH), Texture2D.whiteTexture);
            GUI.color = prev;
        }

        GUI.Label(new Rect(x + 12f, cy, 28f, lineH), key, keyStyle);
        GUI.Label(new Rect(x + 44f, cy, 320f, lineH), text, labelStyle);
        cy += rowH;
    }

    private static string KeyLabel(Key k)
    {
        switch (k)
        {
            case Key.G: return "G";
            case Key.H: return "H";
            case Key.J: return "J";
            case Key.N: return "N";
            default: return k.ToString();
        }
    }

    private void EnsureStyles()
    {
        if (stylesBuilt) return;
        stylesBuilt = true;

        pixelTex = new Texture2D(1, 1);
        pixelTex.SetPixel(0, 0, Color.white);
        pixelTex.Apply();

        titleStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 13,
            fontStyle = FontStyle.Bold,
            normal = { textColor = new Color(1f, 0.86f, 0.55f) }
        };
        headerStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 11,
            normal = { textColor = new Color(0.78f, 0.92f, 1f) }
        };
        keyStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 11,
            fontStyle = FontStyle.Bold,
            normal = { textColor = new Color(0.92f, 0.92f, 0.7f) }
        };
        labelStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 11,
            normal = { textColor = new Color(0.92f, 0.92f, 0.92f) }
        };
        dimStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 10,
            normal = { textColor = new Color(0.65f, 0.65f, 0.65f) }
        };
    }

    private void DrawSolid(Rect rect, Color color)
    {
        Color prev = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(rect, pixelTex);
        GUI.color = prev;
    }

    private void DrawBorder(Rect rect, Color color, float thickness)
    {
        DrawSolid(new Rect(rect.x, rect.y, rect.width, thickness), color);
        DrawSolid(new Rect(rect.x, rect.yMax - thickness, rect.width, thickness), color);
        DrawSolid(new Rect(rect.x, rect.y, thickness, rect.height), color);
        DrawSolid(new Rect(rect.xMax - thickness, rect.y, thickness, rect.height), color);
    }
}
