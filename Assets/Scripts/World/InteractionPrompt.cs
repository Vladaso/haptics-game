using UnityEngine;
using UnityEngine.UIElements;

public class InteractionPrompt : MonoBehaviour
{
    public static InteractionPrompt Instance { get; private set; }

    private UIDocument _document;
    private VisualElement _root;
    private Label _label;
    private bool _visible;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => Instance = null;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        _document = GetComponent<UIDocument>();
        if (_document == null)
        {
            Debug.LogWarning("InteractionPrompt: missing UIDocument.");
            enabled = false;
            return;
        }

        // Hide before Start() so there's no visible frame on startup.
        var root = _document.rootVisualElement;
        if (root != null)
        {
            root.style.display = DisplayStyle.None;
            root.pickingMode   = PickingMode.Ignore;
        }
    }

    private void Start()
    {
        if (_document == null) return;

        _root = _document.rootVisualElement;
        if (_root == null)
        {
            Debug.LogWarning("InteractionPrompt: rootVisualElement is null.");
            enabled = false;
            return;
        }

        var sheet = Resources.Load<StyleSheet>("InteractionPromptStyle");
        if (sheet != null)
            _root.styleSheets.Add(sheet);
        else
            Debug.LogWarning("InteractionPrompt: InteractionPromptStyle stylesheet not found in Resources.");

        _label = _root.Q<Label>("PromptLabel");
        if (_label == null) Debug.LogWarning("InteractionPrompt: PromptLabel not found in UXML.");

        Debug.Log("[InteractionPrompt] Initialised and ready.");
        SetVisible(false);
    }

    public void Show(IInteractable interactable)
    {
        if (interactable == null) { SetVisible(false); return; }
        if (interactable is UnityEngine.Object obj && obj == null) { SetVisible(false); return; }
        if (_label != null) _label.text = $"Press <b>E</b> to {interactable.PromptText}";
        SetVisible(true);
    }

    private void SetVisible(bool visible)
    {
        if (_visible == visible) return;
        _visible = visible;
        if (_root == null) return;
        _root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        _root.pickingMode   = PickingMode.Ignore; // prompt is non-interactive overlay
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }
}
