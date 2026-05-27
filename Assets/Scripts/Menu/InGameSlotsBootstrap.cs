using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

public static class InGameSlotsBootstrap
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
        CreateSlotsUI();
    }

    private static void CreateSlotsUI()
    {
        const string docName = "InGameSlotsDocument";
        if (GameObject.Find(docName) != null) return;

        VisualTreeAsset uxml = Resources.Load<VisualTreeAsset>("InGameSlots");
        if (uxml == null)
        {
            Debug.LogWarning("InGameSlotsBootstrap: Missing UXML at Resources/InGameSlots.uxml");
            return;
        }

        GameObject go = new GameObject(docName);
        UIDocument doc = go.AddComponent<UIDocument>();

        PanelSettings ps = ScriptableObject.CreateInstance<PanelSettings>();
        ps.name = "InGameSlotsPanelSettings (Runtime)";
        ps.scaleMode = PanelScaleMode.ScaleWithScreenSize;
        ps.referenceResolution = new Vector2Int(1920, 1080);
        ps.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
        ps.match = 0.5f;
        ps.themeStyleSheet = Resources.Load<ThemeStyleSheet>("UnityDefaultRuntimeTheme");
        ps.sortingOrder = 5; // above world, below pause menu (10)

        doc.panelSettings = ps;
        doc.visualTreeAsset = uxml;

        go.AddComponent<InGameSlotsController>();
    }
}
