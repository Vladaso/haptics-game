using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

public static class QuestMenuBootstrap
{
    private const string DocumentName    = "QuestMenuUIDocument";
    private const string UxmlResourcePath = "QuestMenu";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void RegisterSceneHook()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (Application.isBatchMode) return; // No UI on a headless/dedicated server.
        if (!scene.IsValid() || scene.name != "MainScene")
            return;

        CreateQuestMenuUI();
    }

    private static void CreateQuestMenuUI()
    {
        if (GameObject.Find(DocumentName) != null) return;

        VisualTreeAsset uxml = Resources.Load<VisualTreeAsset>(UxmlResourcePath);
        if (uxml == null)
        {
            Debug.LogWarning("QuestMenuBootstrap: Missing UXML at Resources/QuestMenu.uxml");
            return;
        }

        GameObject documentObject = new GameObject(DocumentName);
        UIDocument document       = documentObject.AddComponent<UIDocument>();

        PanelSettings panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
        panelSettings.name               = "QuestMenuPanelSettings (Runtime)";
        panelSettings.scaleMode          = PanelScaleMode.ScaleWithScreenSize;
        panelSettings.referenceResolution = new Vector2Int(1920, 1080);
        panelSettings.screenMatchMode    = PanelScreenMatchMode.MatchWidthOrHeight;
        panelSettings.match              = 0.5f;
        panelSettings.themeStyleSheet    = Resources.Load<ThemeStyleSheet>("UnityDefaultRuntimeTheme");
        panelSettings.sortingOrder       = 8;

        document.panelSettings   = panelSettings;
        document.visualTreeAsset = uxml;

        documentObject.AddComponent<QuestMenuController>();
    }
}
