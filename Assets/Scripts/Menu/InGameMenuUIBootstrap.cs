using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

public static class InGameMenuUIBootstrap
{
    private const string DocumentName = "InGameMenuUIDocument";
    private const string UxmlResourcePath = "InGameMenu";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void RegisterSceneHook()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (Application.isBatchMode) return; // No UI on a headless/dedicated server.
        if (!scene.IsValid() || scene.name != "MainScene")
        {
            return;
        }

        CreateInGameMenuUI();
    }

    private static void CreateInGameMenuUI()
    {
        if (GameObject.Find(DocumentName) != null)
        {
            return;
        }

        VisualTreeAsset uxml = Resources.Load<VisualTreeAsset>(UxmlResourcePath);
        if (uxml == null)
        {
            Debug.LogWarning("InGameMenuUIBootstrap: Missing UXML at Resources/UI/InGameMenu.uxml");
            return;
        }

        GameObject documentObject = new GameObject(DocumentName);
        UIDocument document = documentObject.AddComponent<UIDocument>();
        PanelSettings panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
        panelSettings.name = "InGameMenuPanelSettings (Runtime)";
        panelSettings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
        panelSettings.referenceResolution = new Vector2Int(1920, 1080);
        panelSettings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
        panelSettings.match = 0.5f;
        panelSettings.themeStyleSheet = Resources.Load<ThemeStyleSheet>("UnityDefaultRuntimeTheme");
        panelSettings.sortingOrder = 10;
        document.panelSettings = panelSettings;
        document.visualTreeAsset = uxml;

        documentObject.AddComponent<InGameMenuController>();
    }
}
