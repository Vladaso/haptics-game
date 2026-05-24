using UnityEngine;
using UnityEngine.SceneManagement;

// Auto-creates the NpcMinimapMarkers manager when MainScene loads, so NPC markers
// require zero manual scene setup (mirrors QuestToastBootstrap).
public static class NpcMinimapMarkersBootstrap
{
    private const string ManagerName = "NpcMinimapMarkers";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void RegisterSceneHook()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!scene.IsValid() || scene.name != "MainScene") return;
        if (GameObject.Find(ManagerName) != null) return;

        var go = new GameObject(ManagerName);
        go.AddComponent<NpcMinimapMarkers>();
    }
}
