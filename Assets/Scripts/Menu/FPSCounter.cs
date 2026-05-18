using UnityEngine;
using UnityEngine.UIElements;

public class FPSCounter : MonoBehaviour
{
    private Label _label;
    private float _elapsed;
    private int   _frames;

    private void Start()
    {
        var doc = GetComponent<UIDocument>();
        if (doc == null) return;

        _label = doc.rootVisualElement.Q<Label>("FPSLabel");
        ApplyVisibility(GameSettings.ShowFps);
        GameSettings.OnShowFpsChanged += ApplyVisibility;
    }

    private void Update()
    {
        if (_label == null || !GameSettings.ShowFps) return;

        _frames++;
        _elapsed += Time.unscaledDeltaTime;
        if (_elapsed >= 0.5f)
        {
            _label.text = $"{Mathf.RoundToInt(_frames / _elapsed)} FPS";
            _frames  = 0;
            _elapsed = 0f;
        }
    }

    private void ApplyVisibility(bool show)
    {
        if (_label == null) return;
        _label.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
    }

    private void OnDestroy()
    {
        GameSettings.OnShowFpsChanged -= ApplyVisibility;
    }
}
