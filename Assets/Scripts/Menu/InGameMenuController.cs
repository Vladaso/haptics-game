using UnityEngine;
using UnityEngine.UIElements;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public class InGameMenuController : MonoBehaviour
{
    public static bool IsMenuOpen { get; private set; }

    private UIDocument _document;
    private VisualElement _root;
    private Button _resumeButton;
    private Button _settingsButton;
    private Button _quitButton;
    private Button _backButton;
    private VisualElement _buttonGroup;
    private VisualElement _settingsPanel;
    private VisualElement _muteSoundCheck;
    private VisualElement _showFpsCheck;
    private bool _isPaused;
    private bool _previousCursorVisible;
    private CursorLockMode _previousCursorLock;

    private void Awake()
    {
        _document = GetComponent<UIDocument>();
        if (_document == null)
        {
            Debug.LogWarning("InGameMenuController: Missing UIDocument.");
            enabled = false;
            return;
        }

        // Hide before Start() — InGameMenu.uxml uses .menu-root (flex + fullscreen dimmer in USS)
        // so one frame of default layout blocks the whole screen until Start() runs.
        VisualElement root = _document.rootVisualElement;
        if (root != null)
        {
            root.style.display = DisplayStyle.None;
            root.pickingMode = PickingMode.Ignore;
        }
    }

    private void Start()
    {
        if (_document == null) return;

        _root = _document.rootVisualElement;
        if (_root == null)
        {
            Debug.LogWarning("InGameMenuController: rootVisualElement is null.");
            enabled = false;
            return;
        }

        _resumeButton   = _root.Q<Button>("ResumeButton");
        _settingsButton = _root.Q<Button>("SettingsButton");
        _quitButton     = _root.Q<Button>("QuitButton");
        _backButton     = _root.Q<Button>("BackButton");
        _buttonGroup    = _root.Q<VisualElement>("ButtonGroup");
        _settingsPanel  = _root.Q<VisualElement>("SettingsPanel");

        if (_resumeButton   == null) Debug.LogWarning("InGameMenuController: ResumeButton not found.");
        if (_settingsButton == null) Debug.LogWarning("InGameMenuController: SettingsButton not found.");
        if (_quitButton     == null) Debug.LogWarning("InGameMenuController: QuitButton not found.");
        if (_backButton     == null) Debug.LogWarning("InGameMenuController: BackButton not found.");
        if (_buttonGroup    == null) Debug.LogWarning("InGameMenuController: ButtonGroup not found.");
        if (_settingsPanel  == null) Debug.LogWarning("InGameMenuController: SettingsPanel not found.");

        if (_resumeButton   != null) _resumeButton.clicked   += HandleResumeClicked;
        if (_settingsButton != null) _settingsButton.clicked += HandleSettingsClicked;
        if (_quitButton     != null) _quitButton.clicked     += HandleQuitClicked;
        if (_backButton     != null) _backButton.clicked     += HandleBackClicked;

        var muteSoundRow = _root.Q<VisualElement>("MuteSoundRow");
        var showFpsRow   = _root.Q<VisualElement>("ShowFpsRow");
        _muteSoundCheck  = _root.Q<VisualElement>("MuteSoundCheck");
        _showFpsCheck    = _root.Q<VisualElement>("ShowFpsCheck");

        if (muteSoundRow != null) muteSoundRow.AddManipulator(new Clickable(ToggleMuteSound));
        if (showFpsRow   != null) showFpsRow.AddManipulator(new Clickable(ToggleShowFps));

        SyncCheckboxes();
        SetMenuVisible(false);
    }

    private void Update()
    {
        if (IsPausePressed())
            TogglePause();
    }

    private static bool IsPausePressed()
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
#else
        return Input.GetKeyDown(KeyCode.Escape);
#endif
    }

    private void TogglePause() => SetPaused(!_isPaused);

    private void SetPaused(bool paused)
    {
        if (_isPaused == paused) return;

        _isPaused  = paused;
        IsMenuOpen = paused;

        if (paused)
        {
            _previousCursorVisible = UnityEngine.Cursor.visible;
            _previousCursorLock    = UnityEngine.Cursor.lockState;
            UnityEngine.Cursor.visible   = true;
            UnityEngine.Cursor.lockState = CursorLockMode.Confined;
        }
        else
        {
            UnityEngine.Cursor.visible   = _previousCursorVisible;
            UnityEngine.Cursor.lockState = _previousCursorLock;
        }

        SetMenuVisible(paused);
    }

    private void SetMenuVisible(bool visible)
    {
        if (_root == null) return;
        _root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        _root.pickingMode   = visible ? PickingMode.Position : PickingMode.Ignore;
        if (!visible) ShowButtonGroup();
    }

    private void ShowButtonGroup()
    {
        if (_buttonGroup   != null) _buttonGroup.style.display   = DisplayStyle.Flex;
        if (_settingsPanel != null) _settingsPanel.style.display = DisplayStyle.None;
    }

    private void HandleResumeClicked() => SetPaused(false);
    private void HandleBackClicked()   => ShowButtonGroup();

    private void HandleSettingsClicked()
    {
        if (_buttonGroup   != null) _buttonGroup.style.display   = DisplayStyle.None;
        if (_settingsPanel != null) _settingsPanel.style.display = DisplayStyle.Flex;
        SyncCheckboxes();
    }

    private void HandleQuitClicked()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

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
        SetCheckbox(_showFpsCheck,   GameSettings.ShowFps);
    }

    private static void SetCheckbox(VisualElement el, bool on)
    {
        if (el == null) return;
        if (on) el.AddToClassList("settings-checkbox--on");
        else    el.RemoveFromClassList("settings-checkbox--on");
    }

    private void OnDestroy()
    {
        if (_resumeButton   != null) _resumeButton.clicked   -= HandleResumeClicked;
        if (_settingsButton != null) _settingsButton.clicked -= HandleSettingsClicked;
        if (_quitButton     != null) _quitButton.clicked     -= HandleQuitClicked;
        if (_backButton     != null) _backButton.clicked     -= HandleBackClicked;

        if (_isPaused)
        {
            UnityEngine.Cursor.visible   = _previousCursorVisible;
            UnityEngine.Cursor.lockState = _previousCursorLock;
        }

        if (IsMenuOpen) IsMenuOpen = false;
    }
}
