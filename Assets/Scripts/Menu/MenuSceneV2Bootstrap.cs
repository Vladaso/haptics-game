using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

public static class MenuSceneV2Bootstrap
{
    private const string DocumentName = "MenuV2UIDocument";
    private const string UxmlResourcePath = "MainMenuUI";
    private const string SceneName = "MenuScene";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void RegisterSceneHook()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (Application.isBatchMode) return; // No UI on a headless/dedicated server.
        if (!scene.IsValid() || scene.name != SceneName) return;
        CreateMenuUI();
    }

    private static void CreateMenuUI()
    {
        if (GameObject.Find(DocumentName) != null) return;

        VisualTreeAsset uxml = Resources.Load<VisualTreeAsset>(UxmlResourcePath);
        if (uxml == null)
        {
            Debug.LogWarning($"MenuSceneV2Bootstrap: Missing UXML at Resources/{UxmlResourcePath}.uxml");
            return;
        }

        GameObject documentObject = new GameObject(DocumentName);
        UIDocument document = documentObject.AddComponent<UIDocument>();

        PanelSettings panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
        panelSettings.name = "MenuV2PanelSettings (Runtime)";
        panelSettings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
        panelSettings.referenceResolution = new Vector2Int(1920, 1080);
        panelSettings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
        panelSettings.match = 0.5f;
        panelSettings.themeStyleSheet = Resources.Load<ThemeStyleSheet>("UnityDefaultRuntimeTheme");
        panelSettings.sortingOrder = 10;

        document.panelSettings = panelSettings;
        document.visualTreeAsset = uxml;

        documentObject.AddComponent<MenuControllerV2>();

        // The scene has a legacy Screen Space - Overlay Canvas that renders on top of
        // everything regardless of UIToolkit sort order. Disable it so our panel shows.
        foreach (Canvas canvas in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
        {
            if (canvas.renderMode == RenderMode.ScreenSpaceOverlay)
                canvas.gameObject.SetActive(false);
        }
    }
}
