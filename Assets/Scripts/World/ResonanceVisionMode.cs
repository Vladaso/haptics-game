using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Player-toggled perception overlay (Survey Vision). While active:
///   - A light cool tint + scanlines shift the look without washing out the
///     colourful world.
///   - EntityHeatSignature components draw heat columns + sonar ground-rings on
///     animals / players / sources (the heat AND audio cues, unified — there is
///     no longer a separate layer to switch).
///
/// It is a PURE local render filter: it does NOT touch Time.timeScale or any
/// networked state, so it is safe in multiplayer (each client toggles its own
/// view independently).
///
/// Toggle: V. Self-disposes on scene unload.
/// </summary>
public sealed class ResonanceVisionMode : MonoBehaviour
{
    public static ResonanceVisionMode Instance { get; private set; }
    public static bool IsActive { get; private set; }

    public static event Action<bool> ActiveChanged; // true=entered, false=exited

    private Canvas   canvas;
    private RawImage tintImage;
    private RawImage scanlineImage;
    private Text     hudLabel;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void RegisterSceneHook() => SceneManager.sceneLoaded += OnSceneLoaded;

    // Disabled for now: the full-screen vision overlay was visually noisy and not
    // integrated into the quest loop. Path tracing (ResonancePointCloudView) is a
    // separate system and is unaffected. Flip to true to re-enable.
    private const bool Enabled = false;

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!Enabled) return;
        if (!scene.IsValid()) return;
        string name = scene.name;
        if (string.IsNullOrEmpty(name) || !name.ToLowerInvariant().Contains("main")) return;
        if (Instance != null) return;

        GameObject go = new GameObject("Resonance Vision Mode");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<ResonanceVisionMode>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        BuildCanvas();
        ApplyVisuals(false);
    }

    private void BuildCanvas()
    {
        canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 800;
        gameObject.AddComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        gameObject.AddComponent<GraphicRaycaster>().enabled = false;

        GameObject tintGO = new GameObject("Tint", typeof(RectTransform));
        tintGO.transform.SetParent(transform, false);
        tintImage = tintGO.AddComponent<RawImage>();
        tintImage.raycastTarget = false;
        StretchToScreen(tintImage.rectTransform);

        GameObject scanGO = new GameObject("Scanlines", typeof(RectTransform));
        scanGO.transform.SetParent(transform, false);
        scanlineImage = scanGO.AddComponent<RawImage>();
        scanlineImage.raycastTarget = false;
        StretchToScreen(scanlineImage.rectTransform);
        scanlineImage.texture = BuildScanlineTexture();
        scanlineImage.uvRect = new Rect(0f, 0f, 1f, 80f);

        GameObject hudGO = new GameObject("HUD", typeof(RectTransform));
        hudGO.transform.SetParent(transform, false);
        var hudRT = hudGO.GetComponent<RectTransform>();
        hudRT.anchorMin = new Vector2(0.5f, 1f);
        hudRT.anchorMax = new Vector2(0.5f, 1f);
        hudRT.pivot     = new Vector2(0.5f, 1f);
        hudRT.anchoredPosition = new Vector2(0f, -16f);
        hudRT.sizeDelta = new Vector2(520f, 30f);
        hudLabel = hudGO.AddComponent<Text>();
        hudLabel.font      = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        hudLabel.fontSize  = 17;
        hudLabel.color     = new Color(0.78f, 1f, 0.95f);
        hudLabel.alignment = TextAnchor.UpperCenter;
        hudLabel.raycastTarget = false;
        hudLabel.text = "◢ SURVEY VISION ◣      [V] exit";
    }

    private static void StretchToScreen(RectTransform rt)
    {
        rt.anchorMin = new Vector2(0f, 0f);
        rt.anchorMax = new Vector2(1f, 1f);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    private static Texture2D BuildScanlineTexture()
    {
        Texture2D tex = new Texture2D(1, 4, TextureFormat.RGBA32, false);
        tex.SetPixels(new Color[]
        {
            new Color(0f, 0f, 0f, 0.18f),
            new Color(0f, 0f, 0f, 0f),
            new Color(0f, 0f, 0f, 0.08f),
            new Color(0f, 0f, 0f, 0f),
        });
        tex.filterMode = FilterMode.Point;
        tex.wrapMode   = TextureWrapMode.Repeat;
        tex.Apply();
        return tex;
    }

    private void Update()
    {
        Keyboard kb = Keyboard.current;
        if (kb == null) return;
        if (kb.vKey.wasPressedThisFrame) Toggle();
    }

    public void Toggle() => SetActive(!IsActive);

    public void SetActive(bool on)
    {
        if (on == IsActive) return;
        IsActive = on;
        ApplyVisuals(on);
        ActiveChanged?.Invoke(on);
        // NOTE: deliberately does NOT alter Time.timeScale — pure local visual,
        // multiplayer-safe.
    }

    private void ApplyVisuals(bool visible)
    {
        if (canvas == null) return;
        canvas.enabled = visible;
        if (!visible) return;

        // Light cool tint — keeps the colourful world readable; entity glows do the work.
        tintImage.color     = new Color(0.26f, 0.40f, 0.72f, 0.22f);
        scanlineImage.color = new Color(1f, 1f, 1f, 0.5f);
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }
}
