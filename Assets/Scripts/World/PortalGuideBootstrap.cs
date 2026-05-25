using UnityEngine;
using UnityEngine.SceneManagement;

// Creates a standalone PortalGuide manager when MainScene loads. The guide resolves
// the portal by name at runtime, so it works even though the portal is just a prefab
// instance with no script on it.
public static class PortalGuideBootstrap
{
    private const string ManagerName = "PortalGuide";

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
        go.AddComponent<PortalGuide>();
    }
}
