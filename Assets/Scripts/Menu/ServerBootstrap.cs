using UnityEngine;
using UnityEngine.SceneManagement;
using FishNet;

public class ServerBootstrap : MonoBehaviour
{
    void Start()
    {
#if UNITY_SERVER
        SceneManager.sceneLoaded += OnGameSceneLoaded;
        SceneManager.LoadScene("MainScene");
#endif
    }

#if UNITY_SERVER
    private void OnGameSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != "MainScene") return;
        SceneManager.sceneLoaded -= OnGameSceneLoaded;
        InstanceFinder.ServerManager.StartConnection();
    }
#endif
}