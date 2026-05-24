using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using FishNet;
using FishNet.Example;

public class MenuController : MonoBehaviour
{
    [SerializeField] private Button startGameButton;
    [SerializeField] private Button settingsButton;
    [SerializeField] private Button quitButton;

    private void Start()
    {
        startGameButton.onClick.AddListener(OnStartClicked);

        if (settingsButton != null)
            settingsButton.onClick.AddListener(OnSettingsClicked);

        if (quitButton != null)
            quitButton.onClick.AddListener(OnQuitClicked);
    }

    public void OnStartClicked()
    {
        SceneManager.sceneLoaded += OnGameSceneLoaded;
        SceneManager.LoadScene("MainScene");
    }

    private void OnGameSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != "MainScene") return;
        SceneManager.sceneLoaded -= OnGameSceneLoaded;

#if !UNITY_EDITOR
        var hud = Object.FindAnyObjectByType<NetworkHudCanvases>();
        if (hud != null) hud.gameObject.SetActive(false);
#endif

#if UNITY_EDITOR
#elif DEVELOPMENT_BUILD
        if (Application.platform != RuntimePlatform.WebGLPlayer)
            InstanceFinder.ServerManager.StartConnection();
        InstanceFinder.ClientManager.StartConnection();
#else
        InstanceFinder.ClientManager.StartConnection();
#endif
    }

    private void OnSettingsClicked()
    {
        Debug.Log("Settings not implemented yet.");
    }

    private void OnQuitClicked()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private void OnSettingsClicked()
    {
        Debug.Log("Settings not implemented yet.");
    }

    private void OnQuitClicked()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private void OnDestroy()
    {
        startGameButton.onClick.RemoveListener(OnStartClicked);

        if (settingsButton != null)
            settingsButton.onClick.RemoveListener(OnSettingsClicked);

        if (quitButton != null)
            quitButton.onClick.RemoveListener(OnQuitClicked);
    }
}
