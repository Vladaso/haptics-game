using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Global pause toggle.
/// - Toggle: Escape (Keyboard) / Start (Gamepad)
/// - Behavior: sets Time.timeScale, cursor state, and AudioListener.pause.
///
/// This component bootstraps itself at runtime so it works without scene wiring.
/// </summary>
public sealed class GamePauseManager : MonoBehaviour
{
    public static bool IsPaused { get; private set; }

    [Header("Cursor")]
    [SerializeField] private CursorLockMode unpausedLockMode = CursorLockMode.Locked;
    [SerializeField] private bool unpausedCursorVisible = false;
    [SerializeField] private CursorLockMode pausedLockMode = CursorLockMode.None;
    [SerializeField] private bool pausedCursorVisible = true;

    [Header("Time")]
    [SerializeField] private float pausedTimeScale = 0f;

    private float _prevTimeScale = 1f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (FindFirstObjectByType<GamePauseManager>() != null)
            return;

        var go = new GameObject(nameof(GamePauseManager));
        DontDestroyOnLoad(go);
        go.AddComponent<GamePauseManager>();
    }

    private void OnDisable()
    {
        // If domain reload happens while paused, try to restore reasonable defaults.
        if (IsPaused)
            SetPaused(false);
    }

    private void Update()
    {
#if ENABLE_INPUT_SYSTEM
        if (ShouldTogglePause_InputSystem())
            TogglePause();
#endif
    }

#if ENABLE_INPUT_SYSTEM
    private static bool ShouldTogglePause_InputSystem()
    {
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            return true;

        if (Gamepad.current != null && Gamepad.current.startButton.wasPressedThisFrame)
            return true;

        return false;
    }
#endif

    public static bool TryTogglePause()
    {
        GamePauseManager mgr = FindFirstObjectByType<GamePauseManager>();
        if (mgr == null)
            return false;

        mgr.TogglePause();
        return true;
    }

    public void TogglePause()
    {
        SetPaused(!IsPaused);
    }

    private void SetPaused(bool paused)
    {
        if (paused == IsPaused)
            return;

        IsPaused = paused;

        if (paused)
        {
            _prevTimeScale = Time.timeScale;
            Time.timeScale = pausedTimeScale;
            AudioListener.pause = true;
            Cursor.lockState = pausedLockMode;
            Cursor.visible = pausedCursorVisible;
        }
        else
        {
            Time.timeScale = Mathf.Approximately(_prevTimeScale, 0f) ? 1f : _prevTimeScale;
            AudioListener.pause = false;
            Cursor.lockState = unpausedLockMode;
            Cursor.visible = unpausedCursorVisible;
        }
    }
}
