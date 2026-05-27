using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

// Drives the EndingScene UI: a "The End" screen with Return to Menu / Quit. Fades in,
// frees the cursor (we just left the locked first-person game), and resets quest state
// so returning to the menu and playing again starts fresh.
public class EndingScreenController : MonoBehaviour
{
    private UIDocument _document;
    private VisualElement _root;
    private Button _menuButton;
    private Button _quitButton;

    private void Start()
    {
        _document = GetComponent<UIDocument>();
        if (_document == null) { enabled = false; return; }

        _root = _document.rootVisualElement;
        if (_root == null) { enabled = false; return; }

        var sheet = Resources.Load<StyleSheet>("EndingScreenStyle");
        if (sheet != null) _root.styleSheets.Add(sheet);
        else Debug.LogWarning("[EndingScreenController] EndingScreenStyle stylesheet not found in Resources.");

        _menuButton = _root.Q<Button>("MenuButton");
        _quitButton = _root.Q<Button>("QuitButton");
        if (_menuButton != null) _menuButton.clicked += OnMenu;
        if (_quitButton != null) _quitButton.clicked += OnQuit;

        UnityEngine.Cursor.lockState = CursorLockMode.None;
        UnityEngine.Cursor.visible = true;

        _root.style.opacity = 0f;
        StartCoroutine(FadeIn());
    }

    private IEnumerator FadeIn()
    {
        float t = 0f;
        const float dur = 1f;
        while (t < dur)
        {
            t += Time.unscaledDeltaTime;
            _root.style.opacity = Mathf.Clamp01(t / dur);
            yield return null;
        }
        _root.style.opacity = 1f;
    }

    private void OnMenu()
    {
        QuestManager.Instance?.ResetForNewGame();
        SceneManager.LoadScene("MenuScene");
    }

    private void OnQuit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private void OnDestroy()
    {
        if (_menuButton != null) _menuButton.clicked -= OnMenu;
        if (_quitButton != null) _quitButton.clicked -= OnQuit;
    }
}
