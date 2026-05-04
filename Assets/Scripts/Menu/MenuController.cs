using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using FishNet;

public class MenuController : MonoBehaviour
{
    [SerializeField] private Button startGameButton;

    private void Start()
    {
        startGameButton.onClick.AddListener(OnStartClicked);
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

#if !UNITY_EDITOR && !DEVELOPMENT_BUILD
        InstanceFinder.ClientManager.StartConnection();
#endif
    }

    private void OnDestroy()
    {
        startGameButton.onClick.RemoveListener(OnStartClicked);
    }
}