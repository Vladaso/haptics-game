using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Unified haptic HUD. Shows the resonance (semantic) layer on top and the physical
/// device layer on the bottom, with the adapter boundary visible between them.
/// Top half reads ResonanceHapticBridge state (intent). Bottom half reads HapticDriver
/// state (reality). The per-channel source tag exposes which layer wrote each actuator
/// most recently, so divergence between intent and reality is immediately legible.
/// </summary>
public sealed class HapticTelemetryHud : MonoBehaviour
{
    private const float PanelWidth = 400f;
    private const float PanelMargin = 12f;
    private const float HeaderHeight = 22f;
    private const float IntentHeight = 22f;
    private const float LogicalRowHeight = 18f;
    private const float PhysicalRowHeight = 20f;
    private const float DividerHeight = 18f;
    private const float FooterHeight = 16f;
    private const float IdleAfterSeconds = 0.4f;

    // F2 shows/hides this telemetry HUD. The physical-channel collapse used to share
    // F3 with the Haptic Demo Console (HapticDemoConsole) — pressing F3 toggled both.
    // They're now decoupled: F3 = demo console, F5 = collapse the physical rows here.
    [SerializeField] private Key toggleVisibilityKey = Key.F2;
    [SerializeField] private Key togglePhysicalKey = Key.F5;

    private HapticDriver driver;
    private bool hudVisible = true;
    private bool physicalCollapsed;
    private bool stylesBuilt;

    private GUIStyle titleStyle;
    private GUIStyle eventStyle;
    private GUIStyle eventIdleStyle;
    private GUIStyle labelStyle;
    private GUIStyle valueStyle;
    private GUIStyle dimStyle;
    private GUIStyle tagStyle;
    private GUIStyle dividerStyle;
    private Texture2D pixelTex;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (FindFirstObjectByType<HapticTelemetryHud>() != null)
            return;
        var go = new GameObject("Haptic Telemetry HUD");
        DontDestroyOnLoad(go);
        go.AddComponent<HapticTelemetryHud>();
    }

    private void Start()
    {
        driver = FindFirstObjectByType<HapticDriver>();
        hudVisible = PlayerPrefs.GetInt("haptic_hud_visible", 0) == 1;
        physicalCollapsed = PlayerPrefs.GetInt("haptic_hud_collapsed", 0) == 1;
    }

    private void Update()
    {
        var kb = Keyboard.current;
        if (kb == null)
            return;

        if (kb[toggleVisibilityKey].wasPressedThisFrame)
        {
            hudVisible = !hudVisible;
            PlayerPrefs.SetInt("haptic_hud_visible", hudVisible ? 1 : 0);
        }
        if (kb[togglePhysicalKey].wasPressedThisFrame)
        {
            physicalCollapsed = !physicalCollapsed;
            PlayerPrefs.SetInt("haptic_hud_collapsed", physicalCollapsed ? 1 : 0);
        }
    }

    private void OnGUI()
    {
        if (!hudVisible)
            return;
        if (driver == null)
        {
            driver = FindFirstObjectByType<HapticDriver>();
            if (driver == null)
                return;
        }
        EnsureStyles();

        int physicalRows = (driver.IsReady && !physicalCollapsed) ? driver.ChannelCount : 0;
        float dividerH = physicalCollapsed ? 0f : DividerHeight;
        float totalH = 8f
                       + HeaderHeight
                       + IntentHeight
                       + 4f * LogicalRowHeight
                       + dividerH
                       + physicalRows * PhysicalRowHeight
                       + FooterHeight
                       + 10f;

        float x = PanelMargin;
        float y = Screen.height - totalH - PanelMargin;
        Rect panel = new Rect(x, y, PanelWidth, totalH);

        DrawSolid(panel, new Color(0f, 0f, 0f, 0.72f));
        DrawBorder(panel, new Color(0.45f, 0.85f, 1f, 0.55f), 1f);

        float cursorY = y + 6f;

        Rect headerRect = new Rect(x + 12f, cursorY, PanelWidth - 24f, HeaderHeight);
        GUI.Label(headerRect, "HAPTIC TELEMETRY", titleStyle);
        GUI.Label(new Rect(x + PanelWidth - 110f, cursorY, 96f, HeaderHeight),
            physicalCollapsed ? $"[{togglePhysicalKey} expand]" : $"[{togglePhysicalKey} collapse]",
            dimStyle);
        cursorY += HeaderHeight;

        DrawIntentLine(x, cursorY);
        cursorY += IntentHeight;

        DrawLogicalBars(x, cursorY);
        cursorY += 4f * LogicalRowHeight;

        if (!physicalCollapsed)
        {
            DrawDivider(x, cursorY);
            cursorY += DividerHeight;
            DrawPhysicalRows(x, cursorY);
            cursorY += physicalRows * PhysicalRowHeight;
        }

        GUI.Label(new Rect(x + 12f, cursorY + 2f, PanelWidth - 24f, FooterHeight),
            $"{toggleVisibilityKey}: hide   {togglePhysicalKey}: collapse physical",
            dimStyle);
    }

    private void DrawIntentLine(float x, float y)
    {
        var lastEvent = ResonanceHapticBridge.LastEvent;
        float sinceEmit = Time.time - ResonanceHapticBridge.LastEmitTime;
        bool idle = lastEvent.Semantic == ResonanceHapticSemantic.None
                    || lastEvent.Semantic == ResonanceHapticSemantic.Stop
                    || sinceEmit > IdleAfterSeconds;

        Rect r = new Rect(x + 12f, y, PanelWidth - 24f, IntentHeight);
        if (idle)
        {
            GUI.Label(r, "Event: idle", eventIdleStyle);
            return;
        }

        string dirTag = lastEvent.Directional ? "  dir" : "";
        string text = $"Event: {lastEvent.Semantic}  amp {lastEvent.Amplitude:F2}  {lastEvent.FrequencyHz:F0}Hz  conf {lastEvent.Confidence:F2}{dirTag}";
        eventStyle.normal.textColor = SemanticColor(lastEvent.Semantic);
        GUI.Label(r, text, eventStyle);
    }

    private void DrawLogicalBars(float x, float y)
    {
        var lastEvent = ResonanceHapticBridge.LastEvent;
        var signals = ResonanceHapticBridge.LastSignals;
        float sinceEmit = Time.time - ResonanceHapticBridge.LastEmitTime;
        bool idle = signals == null
                    || lastEvent.Semantic == ResonanceHapticSemantic.Stop
                    || sinceEmit > IdleAfterSeconds;

        Color barColor = idle ? new Color(0.55f, 0.55f, 0.55f, 0.7f) : SemanticColor(lastEvent.Semantic);
        string[] labels = { "CHEST", "BACK ", "L-LEG", "R-LEG" };
        for (int i = 0; i < 4; i++)
        {
            float amp = (idle || signals == null || i >= signals.Length) ? 0f : Mathf.Clamp01(signals[i].Amplitude);
            DrawNamedBar(x + 12f, y + i * LogicalRowHeight, PanelWidth - 24f, LogicalRowHeight - 3f, labels[i], amp, barColor);
        }
    }

    private void DrawDivider(float x, float y)
    {
        DrawSolid(new Rect(x + 12f, y + DividerHeight * 0.5f, PanelWidth - 24f, 1f),
            new Color(0.45f, 0.85f, 1f, 0.35f));
        GUI.Label(new Rect(x + 12f, y, PanelWidth - 24f, DividerHeight),
            "── adapter translation ──", dividerStyle);
    }

    private void DrawPhysicalRows(float x, float y)
    {
        if (!driver.IsReady)
            return;
        int n = driver.ChannelCount;
        var channels = driver.Channels;
        for (int c = 0; c < n; c++)
        {
            float rowY = y + c * PhysicalRowHeight;
            var state = channels[c];
            string label = HapticDriver.GetChannelLabel(c);
            float gain = state.Gain;

            string tag = "";
            Color tagColor = Color.white;
            switch (driver.GetLastWriteSource(c))
            {
                case HapticWriteSource.TestSignal:
                    tag = "TEST";
                    tagColor = new Color(0.95f, 0.78f, 0.36f);
                    break;
                case HapticWriteSource.ResonanceAdapter:
                    tag = "RES";
                    tagColor = new Color(0.36f, 0.83f, 0.95f);
                    break;
                case HapticWriteSource.Direct:
                    tag = gain > 0.001f ? "DIR" : "";
                    tagColor = new Color(0.95f, 0.61f, 0.36f);
                    break;
            }

            float labelW = 80f;
            float tagW = 38f;
            float infoW = 96f;
            float barX = x + 12f + labelW;
            float barW = PanelWidth - 24f - labelW - infoW - tagW - 12f;

            GUI.Label(new Rect(x + 12f, rowY, labelW, PhysicalRowHeight), label, labelStyle);

            // Bar
            DrawSolid(new Rect(barX, rowY + 3f, barW, PhysicalRowHeight - 7f),
                new Color(1f, 1f, 1f, 0.07f));
            float fill = Mathf.Clamp01(gain / 0.3f);
            if (fill > 0.001f)
            {
                Color fillColor = new Color(0.36f, 0.83f, 0.95f, 0.85f);
                DrawSolid(new Rect(barX, rowY + 3f, barW * fill, PhysicalRowHeight - 7f), fillColor);
            }

            GUI.Label(new Rect(barX + barW + 6f, rowY, infoW, PhysicalRowHeight),
                $"{state.FrequencyHz:F0}Hz g={gain:F2}", valueStyle);

            if (tag.Length > 0)
            {
                Rect tagRect = new Rect(x + PanelWidth - 12f - tagW, rowY + 2f, tagW, PhysicalRowHeight - 4f);
                DrawSolid(tagRect, new Color(tagColor.r, tagColor.g, tagColor.b, 0.22f));
                var prev = tagStyle.normal.textColor;
                tagStyle.normal.textColor = tagColor;
                GUI.Label(tagRect, tag, tagStyle);
                tagStyle.normal.textColor = prev;
            }
        }
    }

    private void DrawNamedBar(float x, float y, float width, float height, string label, float amplitude, Color color)
    {
        float labelW = 60f;
        float valueW = 56f;
        float barX = x + labelW;
        float barW = width - labelW - valueW - 8f;

        GUI.Label(new Rect(x, y, labelW, height), label, labelStyle);

        DrawSolid(new Rect(barX, y + 2f, barW, height - 4f), new Color(1f, 1f, 1f, 0.06f));
        if (amplitude > 0.001f)
        {
            DrawSolid(new Rect(barX, y + 2f, barW * amplitude, height - 4f),
                new Color(color.r, color.g, color.b, 0.85f));
        }

        GUI.Label(new Rect(barX + barW + 6f, y, valueW, height),
            amplitude > 0.001f ? amplitude.ToString("F2") : "0.00", valueStyle);
    }

    private static Color SemanticColor(ResonanceHapticSemantic semantic)
    {
        switch (semantic)
        {
            case ResonanceHapticSemantic.Water:       return new Color(0.36f, 0.71f, 0.95f);
            case ResonanceHapticSemantic.Rain:        return new Color(0.48f, 0.78f, 0.92f);
            case ResonanceHapticSemantic.Storm:       return new Color(0.62f, 0.55f, 0.95f);
            case ResonanceHapticSemantic.Lightning:   return new Color(0.95f, 0.92f, 0.45f);
            case ResonanceHapticSemantic.Predator:    return new Color(0.95f, 0.40f, 0.38f);
            case ResonanceHapticSemantic.AnimalPanic: return new Color(0.95f, 0.62f, 0.38f);
            case ResonanceHapticSemantic.Rift:        return new Color(0.78f, 0.40f, 0.95f);
            case ResonanceHapticSemantic.Portal:      return new Color(0.50f, 0.95f, 0.80f);
            case ResonanceHapticSemantic.ScanReturn:  return new Color(0.92f, 0.78f, 0.40f);
            default:                                  return new Color(0.85f, 0.85f, 0.85f);
        }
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

    private void EnsureStyles()
    {
        if (stylesBuilt)
            return;

        pixelTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        pixelTex.SetPixel(0, 0, Color.white);
        pixelTex.Apply();
        pixelTex.hideFlags = HideFlags.HideAndDontSave;

        titleStyle = new GUIStyle(GUI.skin.label)
        {
            fontStyle = FontStyle.Bold,
            fontSize = 12,
            alignment = TextAnchor.MiddleLeft,
        };
        titleStyle.normal.textColor = new Color(0.85f, 0.96f, 1f);

        eventStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 12,
            alignment = TextAnchor.MiddleLeft,
        };

        eventIdleStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 12,
            alignment = TextAnchor.MiddleLeft,
        };
        eventIdleStyle.normal.textColor = new Color(0.55f, 0.55f, 0.55f);

        labelStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 11,
            alignment = TextAnchor.MiddleLeft,
        };
        labelStyle.normal.textColor = new Color(0.86f, 0.92f, 0.96f);

        valueStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 11,
            alignment = TextAnchor.MiddleLeft,
        };
        valueStyle.normal.textColor = new Color(0.78f, 0.84f, 0.88f);

        dimStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 10,
            alignment = TextAnchor.MiddleLeft,
        };
        dimStyle.normal.textColor = new Color(0.55f, 0.62f, 0.66f);

        tagStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 10,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter,
        };

        dividerStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 10,
            alignment = TextAnchor.MiddleCenter,
        };
        dividerStyle.normal.textColor = new Color(0.55f, 0.74f, 0.85f);

        stylesBuilt = true;
    }
}
