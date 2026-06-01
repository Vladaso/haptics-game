using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>
/// Compact, always-available controls reference. Toggle with F1.
/// Renders every binding from GameKeybinds in grouped columns so the player
/// (and examiners) can see the full, conflict-free key map at a glance.
///
/// Pure IMGUI — no scene setup, no prefab. Auto-bootstrapped in MainScene.
/// </summary>
public sealed class ControlsOverlay : MonoBehaviour
{
    private bool visible;

    private GUIStyle titleStyle;
    private GUIStyle groupStyle;
    private GUIStyle keyStyle;
    private GUIStyle actionStyle;
    private GUIStyle hintStyle;
    private Texture2D panelTex;
    private bool stylesReady;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void RegisterSceneHook()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!scene.IsValid()) return;
        string name = scene.name;
        if (string.IsNullOrEmpty(name) || !name.ToLowerInvariant().Contains("main")) return;
        if (FindFirstObjectByType<ControlsOverlay>() != null) return;

        GameObject go = new GameObject("Controls Overlay");
        DontDestroyOnLoad(go);
        go.AddComponent<ControlsOverlay>();
    }

    private void Update()
    {
        Keyboard kb = Keyboard.current;
        if (kb != null && kb.f1Key.wasPressedThisFrame)
            visible = !visible;
    }

    private void EnsureStyles()
    {
        if (stylesReady) return;
        stylesReady = true;

        panelTex = new Texture2D(1, 1);
        panelTex.SetPixel(0, 0, new Color(0.03f, 0.05f, 0.06f, 0.94f));
        panelTex.Apply();

        titleStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 20, fontStyle = FontStyle.Bold,
            normal = { textColor = new Color(0.85f, 0.97f, 1f) }
        };
        groupStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 13, fontStyle = FontStyle.Bold,
            normal = { textColor = new Color(0.55f, 0.95f, 1f) }
        };
        keyStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 12, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperLeft,
            normal = { textColor = new Color(1f, 0.86f, 0.45f) }
        };
        actionStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 12, normal = { textColor = new Color(0.88f, 0.92f, 0.94f) }
        };
        hintStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 12, fontStyle = FontStyle.Italic,
            normal = { textColor = new Color(0.7f, 0.78f, 0.82f) }
        };
    }

    private void OnGUI()
    {
        EnsureStyles();

        if (!visible)
        {
            // Small persistent hint in the bottom-right.
            GUI.Label(new Rect(Screen.width - 168f, Screen.height - 26f, 160f, 20f),
                      "[F1] Controls", hintStyle);
            return;
        }

        // Centred panel
        float w = 720f, h = 520f;
        float x = (Screen.width  - w) * 0.5f;
        float y = (Screen.height - h) * 0.5f;

        GUI.depth = -500;
        GUI.DrawTexture(new Rect(x, y, w, h), panelTex);
        GUI.Label(new Rect(x + 24f, y + 16f, w - 48f, 28f), "CONTROLS", titleStyle);
        GUI.Label(new Rect(x + w - 180f, y + 20f, 160f, 20f), "[F1] close", hintStyle);

        // Two columns of groups.
        float colW = (w - 72f) * 0.5f;
        float leftX = x + 24f;
        float rightX = x + 36f + colW;
        float topY = y + 56f;

        float ly = topY, ry = topY;

        // Left column: Movement, Scanner, World
        ly = DrawGroup(GameKeybinds.Group.Movement, leftX, ly, colW);
        ly = DrawGroup(GameKeybinds.Group.Scanner,  leftX, ly, colW);
        ly = DrawGroup(GameKeybinds.Group.World,    leftX, ly, colW);

        // Right column: Haptics, Weather, Debug
        ry = DrawGroup(GameKeybinds.Group.Haptics,  rightX, ry, colW);
        ry = DrawGroup(GameKeybinds.Group.Weather,  rightX, ry, colW);
        ry = DrawGroup(GameKeybinds.Group.Debug,    rightX, ry, colW);
    }

    private float DrawGroup(GameKeybinds.Group group, float x, float y, float colW)
    {
        const float rowH = 18f;
        const float keyColW = 120f;

        GUI.Label(new Rect(x, y, colW, 18f), GameKeybinds.GroupTitle(group), groupStyle);
        y += 22f;

        foreach (var b in GameKeybinds.InGroup(group))
        {
            GUI.Label(new Rect(x + 6f, y, keyColW, rowH), b.Keys, keyStyle);
            GUI.Label(new Rect(x + 6f + keyColW, y, colW - keyColW - 6f, rowH), b.Action, actionStyle);
            y += rowH;
        }
        y += 10f; // group spacing
        return y;
    }

    private void OnDestroy()
    {
        if (panelTex != null) Destroy(panelTex);
    }
}
