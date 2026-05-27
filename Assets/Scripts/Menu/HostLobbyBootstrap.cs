using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

public static class HostLobbyBootstrap
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void RegisterSceneHook()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (Application.isBatchMode) return; // No UI on a headless/dedicated server.
        if (!scene.IsValid() || scene.name != "MainScene") return;
        if (!GameConnectionMode.HostingWithoutClient) return;
        CreateHostLobbyUI();
    }

    private static void CreateHostLobbyUI()
    {
        var go  = new GameObject("HostLobbyDocument");
        var doc = go.AddComponent<UIDocument>();

        var ps = ScriptableObject.CreateInstance<PanelSettings>();
        ps.name                = "HostLobbyPanelSettings (Runtime)";
        ps.scaleMode           = PanelScaleMode.ScaleWithScreenSize;
        ps.referenceResolution = new Vector2Int(1920, 1080);
        ps.screenMatchMode     = PanelScreenMatchMode.MatchWidthOrHeight;
        ps.match               = 0.5f;
        ps.themeStyleSheet     = Resources.Load<ThemeStyleSheet>("UnityDefaultRuntimeTheme");
        ps.sortingOrder        = 15;
        doc.panelSettings      = ps;

        var sheet = Resources.Load<StyleSheet>("InGameMenuStyle");
        var root  = doc.rootVisualElement;
        if (sheet != null) root.styleSheets.Add(sheet);

        // Use menu-root class — the proven way to get a full-screen backdrop that also
        // inherits all CSS variables (--gold, --panel-bg, etc.) needed by child classes.
        var wrapper = new VisualElement();
        wrapper.AddToClassList("menu-root");
        wrapper.pickingMode = PickingMode.Position;

        // Apply the same background image as the main menu if available.
        var bgTex = Resources.Load<Texture2D>("background");
        if (bgTex != null)
        {
            wrapper.style.backgroundImage          = new StyleBackground(bgTex);
            wrapper.style.unityBackgroundScaleMode = ScaleMode.ScaleAndCrop;
            wrapper.style.backgroundColor          = new Color(0f, 0f, 0f, 0f);
        }

        root.Add(wrapper);

        // Panel — identical structure to InGame pause menu.
        var panel = new VisualElement();
        panel.AddToClassList("menu-panel");
        panel.style.backgroundColor = new Color(0.063f, 0.039f, 0.016f, 0.97f);

        foreach (var cls in new[] { "corner-tl", "corner-tr", "corner-bl", "corner-br" })
        {
            var c = new VisualElement(); c.AddToClassList(cls); panel.Add(c);
        }

        var title = new Label("HOSTING");
        title.AddToClassList("menu-title");
        panel.Add(title);

        panel.Add(MakeOrnamentRow());

        var sub = new Label("Server is running.\nOthers can join now.");
        sub.style.color          = new Color(0.93f, 0.85f, 0.70f, 0.75f);
        sub.style.fontSize       = 18;
        sub.style.unityTextAlign = TextAnchor.MiddleCenter;
        sub.style.marginBottom   = 20;
        sub.style.whiteSpace     = WhiteSpace.Normal;
        panel.Add(sub);

        var group = new VisualElement();
        group.AddToClassList("button-group");

        var joinBtn = new Button { name = "JoinButton", text = "Join Game" };
        joinBtn.AddToClassList("menu-button");
        joinBtn.AddToClassList("menu-button--primary");
        group.Add(joinBtn);

        var stopBtn = new Button { name = "StopButton", text = "Stop & Return to Menu" };
        stopBtn.AddToClassList("menu-button");
        stopBtn.AddToClassList("menu-button--danger");
        group.Add(stopBtn);

        panel.Add(group);
        panel.Add(MakeOrnamentRow(bottom: true));
        wrapper.Add(panel);

        // Camera — depth 1000 + cullingMask 0: renders last with no geometry, just clears
        // the framebuffer to dark so no stray scene camera bleeds through.
        var cam             = go.AddComponent<Camera>();
        cam.clearFlags      = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.012f, 0.008f, 0.004f, 1f);
        cam.cullingMask     = 0;
        cam.depth           = 1000;
        cam.nearClipPlane   = 0.3f;
        cam.farClipPlane    = 10f;

        go.AddComponent<HostLobbyController>();
    }

    private static VisualElement MakeOrnamentRow(bool bottom = false)
    {
        var row = new VisualElement();
        row.AddToClassList("ornament-row");
        if (bottom) row.AddToClassList("ornament-row--bottom");

        void Add(string cls) { var e = new VisualElement(); e.AddToClassList(cls); row.Add(e); }
        Add("ornament-line"); Add("ornament-gem"); Add("ornament-line-short");
        Add("ornament-diamond");
        Add("ornament-line-short"); Add("ornament-gem"); Add("ornament-line");
        return row;
    }
}
