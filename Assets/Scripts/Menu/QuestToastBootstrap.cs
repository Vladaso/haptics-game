using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

public static class QuestToastBootstrap
{
    private const string DocumentName     = "QuestToastUIDocument";
    private const string UxmlResourcePath = "QuestToast";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void RegisterSceneHook()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (Application.isBatchMode) return; // No UI on a headless/dedicated server.
        if (!scene.IsValid() || scene.name != "MainScene") return;
        CreateToastUI();
    }

    private static void CreateToastUI()
    {
        if (GameObject.Find(DocumentName) != null) return;

        VisualTreeAsset uxml = Resources.Load<VisualTreeAsset>(UxmlResourcePath);
        if (uxml == null)
        {
            Debug.LogWarning("QuestToastBootstrap: Missing UXML at Resources/QuestToast.uxml");
            return;
        }

        GameObject documentObject = new GameObject(DocumentName);
        UIDocument document       = documentObject.AddComponent<UIDocument>();

        PanelSettings panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
        panelSettings.name                = "QuestToastPanelSettings (Runtime)";
        panelSettings.scaleMode           = PanelScaleMode.ScaleWithScreenSize;
        panelSettings.referenceResolution = new Vector2Int(1920, 1080);
        panelSettings.screenMatchMode     = PanelScreenMatchMode.MatchWidthOrHeight;
        panelSettings.match               = 0.5f;
        panelSettings.themeStyleSheet     = Resources.Load<ThemeStyleSheet>("UnityDefaultRuntimeTheme");
        // Above quest menu (8) and dialog (10), so the toast pops over everything.
        panelSettings.sortingOrder        = 20;

        document.panelSettings   = panelSettings;
        document.visualTreeAsset = uxml;

        documentObject.AddComponent<QuestToast>();
        Debug.Log("[QuestToastBootstrap] QuestToast UIDocument created.");
    }
}
