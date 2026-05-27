using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

// Builds the ending screen UIDocument when EndingScene loads — same zero-setup pattern
// as the other UI bootstraps (QuestToast, InGameMenu, etc.).
public static class EndingScreenBootstrap
{
    private const string DocumentName     = "EndingScreenUIDocument";
    private const string UxmlResourcePath = "EndingScreen";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void RegisterSceneHook()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (Application.isBatchMode) return; // No UI on a headless/dedicated server.
        if (!scene.IsValid() || scene.name != "EndingScene") return;
        CreateUI();
    }

    private static void CreateUI()
    {
        if (GameObject.Find(DocumentName) != null) return;

        VisualTreeAsset uxml = Resources.Load<VisualTreeAsset>(UxmlResourcePath);
        if (uxml == null)
        {
            Debug.LogWarning("EndingScreenBootstrap: Missing UXML at Resources/EndingScreen.uxml");
            return;
        }

        GameObject documentObject = new GameObject(DocumentName);
        UIDocument document       = documentObject.AddComponent<UIDocument>();

        PanelSettings panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
        panelSettings.name                = "EndingScreenPanelSettings (Runtime)";
        panelSettings.scaleMode           = PanelScaleMode.ScaleWithScreenSize;
        panelSettings.referenceResolution = new Vector2Int(1920, 1080);
        panelSettings.screenMatchMode     = PanelScreenMatchMode.MatchWidthOrHeight;
        panelSettings.match               = 0.5f;
        panelSettings.themeStyleSheet     = Resources.Load<ThemeStyleSheet>("UnityDefaultRuntimeTheme");
        panelSettings.sortingOrder        = 30;

        document.panelSettings   = panelSettings;
        document.visualTreeAsset = uxml;

        documentObject.AddComponent<EndingScreenController>();
        Debug.Log("[EndingScreenBootstrap] Ending screen created.");
    }
}
