using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

public static class DialogBootstrap
{
    private const string DocumentName     = "DialogUIDocument";
    private const string UxmlResourcePath = "Dialog";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void RegisterSceneHook()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (Application.isBatchMode) return; // No UI on a headless/dedicated server.
        if (!scene.IsValid() || scene.name != "MainScene") return;
        CreateDialogUI();
    }

    private static void CreateDialogUI()
    {
        if (GameObject.Find(DocumentName) != null) return;

        VisualTreeAsset uxml = Resources.Load<VisualTreeAsset>(UxmlResourcePath);
        if (uxml == null)
        {
            Debug.LogWarning("DialogBootstrap: Missing UXML at Resources/Dialog.uxml");
            return;
        }

        GameObject documentObject = new GameObject(DocumentName);
        UIDocument document       = documentObject.AddComponent<UIDocument>();

        PanelSettings panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
        panelSettings.name                = "DialogPanelSettings (Runtime)";
        panelSettings.scaleMode           = PanelScaleMode.ScaleWithScreenSize;
        panelSettings.referenceResolution = new Vector2Int(1920, 1080);
        panelSettings.screenMatchMode     = PanelScreenMatchMode.MatchWidthOrHeight;
        panelSettings.match               = 0.5f;
        panelSettings.themeStyleSheet     = Resources.Load<ThemeStyleSheet>("UnityDefaultRuntimeTheme");
        // Above the proximity prompt (5) and the quest menu (8), so dialog covers both.
        panelSettings.sortingOrder        = 10;

        document.panelSettings   = panelSettings;
        document.visualTreeAsset = uxml;

        documentObject.AddComponent<DialogController>();
    }
}
