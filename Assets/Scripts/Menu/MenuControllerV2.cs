using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using FishNet;
using FishNet.Example;

public class MenuControllerV2 : MonoBehaviour
{
    private UIDocument _document;

    // ── Buttons ───────────────────────────────────────────────────────────────
    private Button _startButton;
    private Button _settingsButton;
    private Button _quitButton;
    private Button _settingsBackButton;

    // ── Panels ────────────────────────────────────────────────────────────────
    private VisualElement _mainPanel;
    private VisualElement _settingsPanel;

    // ── Settings checkboxes ───────────────────────────────────────────────────
    private VisualElement _muteSoundCheck;
    private VisualElement _showFpsCheck;

    private void Start()
    {
        _document = GetComponent<UIDocument>();
        if (_document == null)
        {
            Debug.LogWarning("MenuControllerV2: Missing UIDocument.");
            return;
        }

        VisualElement root = _document.rootVisualElement;
        if (root == null)
        {
            Debug.LogWarning("MenuControllerV2: rootVisualElement is null.");
            return;
        }

        _startButton = root.Q<Button>("StartButton");
        _settingsButton = root.Q<Button>("SettingsButton");
        _quitButton = root.Q<Button>("QuitButton");
        _settingsBackButton = root.Q<Button>("BackButton");
        _mainPanel = root.Q<VisualElement>("MainPanel");
        _settingsPanel = root.Q<VisualElement>("SettingsPanel");

        if (_startButton != null) _startButton.clicked += OnStartClicked;
        if (_settingsButton != null) _settingsButton.clicked += OnSettingsClicked;
        if (_quitButton != null) _quitButton.clicked += OnQuitClicked;
        if (_settingsBackButton != null) _settingsBackButton.clicked += OnSettingsBackClicked;

        _muteSoundCheck = root.Q<VisualElement>("MuteSoundCheck");
        _showFpsCheck = root.Q<VisualElement>("ShowFpsCheck");

        var muteSoundRow = root.Q<VisualElement>("MuteSoundRow");
        var showFpsRow = root.Q<VisualElement>("ShowFpsRow");
        if (muteSoundRow != null) muteSoundRow.AddManipulator(new Clickable(ToggleMuteSound));
        if (showFpsRow != null) showFpsRow.AddManipulator(new Clickable(ToggleShowFps));

        SyncCheckboxes();
        ShowPanel(_mainPanel);
    }

    private void OnDestroy()
    {
        if (_startButton != null) _startButton.clicked -= OnStartClicked;
        if (_settingsButton != null) _settingsButton.clicked -= OnSettingsClicked;
        if (_quitButton != null) _quitButton.clicked -= OnQuitClicked;
        if (_settingsBackButton != null) _settingsBackButton.clicked -= OnSettingsBackClicked;
    }

    // ── Navigation ────────────────────────────────────────────────────────────

    private void OnSettingsBackClicked() => ShowPanel(_mainPanel);

    private void OnSettingsClicked()
    {
        ShowPanel(_settingsPanel);
        SyncCheckboxes();
    }

    private void ShowPanel(VisualElement target)
    {
        foreach (var panel in new[] { _mainPanel, _settingsPanel })
        {
            if (panel == null) continue;
            panel.style.display = panel == target ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }

    // ── Connection ────────────────────────────────────────────────────────────

    private void OnStartClicked()
    {
        SceneManager.sceneLoaded += OnGameSceneLoaded;
        SceneManager.LoadScene("MainScene");
    }

    private void OnGameSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != "MainScene") return;
        SceneManager.sceneLoaded -= OnGameSceneLoaded;

        // Editor: keep FishNet demo HUD for manual Start Server / Start Client. Player builds:
        // hide it and connect from code (dev: host; release: client only).
#if !UNITY_EDITOR
        var hud = Object.FindAnyObjectByType<NetworkHudCanvases>();
        if (hud != null) hud.gameObject.SetActive(false);
#endif

#if !UNITY_EDITOR
        UnityEngine.Cursor.lockState = CursorLockMode.Locked;
        UnityEngine.Cursor.visible = false;
#endif

#if UNITY_EDITOR
        // Networking via NetworkHudCanvases.OnGUI
#elif DEVELOPMENT_BUILD
        if (Application.platform != RuntimePlatform.WebGLPlayer)
            InstanceFinder.ServerManager.StartConnection();
        InstanceFinder.ClientManager.StartConnection();
#else
        InstanceFinder.ClientManager.StartConnection();
#endif
    }

    // ── Quit ──────────────────────────────────────────────────────────────────

    private void OnQuitClicked()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // ── Settings ──────────────────────────────────────────────────────────────

    private void ToggleMuteSound()
    {
        GameSettings.SetMuteSound(!GameSettings.MuteSound);
        SyncCheckboxes();
    }

    private void ToggleShowFps()
    {
        GameSettings.SetShowFps(!GameSettings.ShowFps);
        SyncCheckboxes();
    }

    private void SyncCheckboxes()
    {
        SetCheckbox(_muteSoundCheck, GameSettings.MuteSound);
        SetCheckbox(_showFpsCheck, GameSettings.ShowFps);
    }

    private static void SetCheckbox(VisualElement el, bool on)
    {
        if (el == null) return;
        if (on) el.AddToClassList("settings-checkbox--on");
        else el.RemoveFromClassList("settings-checkbox--on");
    }
}
