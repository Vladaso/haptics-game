using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

public static class FPSCounterBootstrap
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void RegisterSceneHook()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!scene.IsValid() || scene.name != "MainScene") return;
        CreateFPSCounter();
    }

    private static void CreateFPSCounter()
    {
        if (Application.isBatchMode) return;
        if (GameObject.Find("FPSCounterDocument") != null) return;

        var go  = new GameObject("FPSCounterDocument");
        var doc = go.AddComponent<UIDocument>();

        var ps = ScriptableObject.CreateInstance<PanelSettings>();
        ps.name                  = "FPSCounterPanelSettings (Runtime)";
        ps.scaleMode             = PanelScaleMode.ScaleWithScreenSize;
        ps.referenceResolution   = new Vector2Int(1920, 1080);
        ps.screenMatchMode       = PanelScreenMatchMode.MatchWidthOrHeight;
        ps.match                 = 0.5f;
        ps.themeStyleSheet       = Resources.Load<ThemeStyleSheet>("UnityDefaultRuntimeTheme");
        ps.sortingOrder          = 20;
        doc.panelSettings        = ps;

        var label = new Label("-- FPS");
        label.name = "FPSLabel";
        label.style.position          = Position.Absolute;
        label.style.top               = 10;
        label.style.right             = 14;
        label.style.color             = new Color(0.95f, 0.92f, 0.25f, 1f);
        label.style.fontSize          = 18;
        label.style.unityTextAlign    = TextAnchor.UpperRight;
        label.style.backgroundColor   = new Color(0f, 0f, 0f, 0.55f);
        label.style.paddingLeft       = 7;
        label.style.paddingRight      = 7;
        label.style.paddingTop        = 3;
        label.style.paddingBottom     = 3;
        label.style.borderTopLeftRadius     = 4;
        label.style.borderTopRightRadius    = 4;
        label.style.borderBottomLeftRadius  = 4;
        label.style.borderBottomRightRadius = 4;
        label.style.display           = DisplayStyle.None;

        doc.rootVisualElement.Add(label);
        go.AddComponent<FPSCounter>();
    }
}
