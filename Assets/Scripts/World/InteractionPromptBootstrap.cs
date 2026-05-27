using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

public static class InteractionPromptBootstrap
{
    private const string DocumentName     = "InteractionPromptUIDocument";
    private const string UxmlResourcePath = "InteractionPrompt";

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

        CreatePromptUI();
    }

    private static void CreatePromptUI()
    {
        if (GameObject.Find(DocumentName) != null) return;

        VisualTreeAsset uxml = Resources.Load<VisualTreeAsset>(UxmlResourcePath);
        if (uxml == null)
        {
            Debug.LogWarning("InteractionPromptBootstrap: Missing UXML at Resources/InteractionPrompt.uxml");
            return;
        }

        GameObject documentObject = new GameObject(DocumentName);
        UIDocument document       = documentObject.AddComponent<UIDocument>();

        PanelSettings panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
        panelSettings.name                = "InteractionPromptPanelSettings (Runtime)";
        panelSettings.scaleMode           = PanelScaleMode.ScaleWithScreenSize;
        panelSettings.referenceResolution = new Vector2Int(1920, 1080);
        panelSettings.screenMatchMode     = PanelScreenMatchMode.MatchWidthOrHeight;
        panelSettings.match               = 0.5f;
        panelSettings.themeStyleSheet     = Resources.Load<ThemeStyleSheet>("UnityDefaultRuntimeTheme");
        // Below QuestMenu (8) and InGameMenu so menus draw over the prompt.
        panelSettings.sortingOrder        = 5;

        document.panelSettings   = panelSettings;
        document.visualTreeAsset = uxml;

        documentObject.AddComponent<InteractionPrompt>();
    }
}
