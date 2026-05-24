using UnityEngine;
using UnityEngine.SceneManagement;

// Auto-creates the WorldMap (full-screen M map) controller when MainScene loads.
public static class WorldMapBootstrap
{
    private const string ManagerName = "WorldMap";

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
        go.AddComponent<WorldMap>();
    }
}
