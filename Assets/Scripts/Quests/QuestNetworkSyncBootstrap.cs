using UnityEngine;
using UnityEngine.SceneManagement;

// Creates the QuestNetworkSync manager on MainScene load, on every peer (server and
// clients). Scene-scoped so its broadcast handlers unregister when the scene unloads.
public static class QuestNetworkSyncBootstrap
{
    private const string ManagerName = "QuestNetworkSync";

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
        go.AddComponent<QuestNetworkSync>();
    }
}
