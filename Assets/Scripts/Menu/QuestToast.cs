using System.Collections;
using UnityEngine;
using UnityEngine.UIElements;

// Top-of-screen "Quest Completed!" banner that fades in, holds, then fades out.
// Listens to QuestManager.QuestCompleted and animates automatically.
public class QuestToast : MonoBehaviour
{
    public static QuestToast Instance { get; private set; }

    [Tooltip("Seconds for the fade-in.")]
    [SerializeField] private float fadeInSeconds = 0.35f;

    [Tooltip("Seconds the toast stays at full opacity.")]
    [SerializeField] private float holdSeconds = 2.5f;

    [Tooltip("Seconds for the fade-out.")]
    [SerializeField] private float fadeOutSeconds = 0.7f;

    [Tooltip("Logs lifecycle events to the Console for diagnosing why the toast may not appear.")]
    [SerializeField] private bool verboseLogging = true;

    private UIDocument _document;
    private VisualElement _root;
    private Label _titleLabel;
    private Label _questLabel;
    private Coroutine _routine;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => Instance = null;

    private void Awake()
    {
        if (verboseLogging) Debug.Log("[QuestToast] Awake");

        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;

        _document = GetComponent<UIDocument>();
        if (_document == null)
        {
            Debug.LogWarning("[QuestToast] Missing UIDocument component.");
            enabled = false;
            return;
        }

        var root = _document.rootVisualElement;
        if (root != null)
        {
            root.style.opacity = 0f;
            root.style.display = DisplayStyle.None;
            root.pickingMode   = PickingMode.Ignore;
        }
    }

    private void Start()
    {
        if (_document == null) return;
        _root = _document.rootVisualElement;
        if (_root == null) { enabled = false; return; }

        var sheet = Resources.Load<StyleSheet>("QuestToastStyle");
        if (sheet != null) _root.styleSheets.Add(sheet);
        else Debug.LogWarning("[QuestToast] QuestToastStyle stylesheet not found in Resources.");

        _titleLabel = _root.Q<Label>("ToastTitle");
        _questLabel = _root.Q<Label>("ToastQuest");

        if (_titleLabel == null) Debug.LogWarning("[QuestToast] ToastTitle not found in UXML.");
        if (_questLabel == null) Debug.LogWarning("[QuestToast] ToastQuest not found in UXML.");

        _root.style.opacity = 0f;
        _root.style.display = DisplayStyle.None;

        if (verboseLogging) Debug.Log("[QuestToast] Initialised and listening for QuestCompleted.");
    }

    private void OnEnable()
    {
        QuestManager.QuestCompleted += OnQuestCompleted;
    }

    private void OnDisable()
    {
        QuestManager.QuestCompleted -= OnQuestCompleted;
    }

    private void OnQuestCompleted(Quest q)
    {
        if (verboseLogging) Debug.Log($"[QuestToast] QuestCompleted received: {q?.title}");
        if (q == null) return;
        Show(q);
    }

    public void Show(Quest q)
    {
        if (_root == null) { Debug.LogWarning("[QuestToast] Show called but _root is null."); return; }

        if (_titleLabel != null) _titleLabel.text = "Quest Completed!";
        if (_questLabel != null) _questLabel.text = q != null ? (string.IsNullOrEmpty(q.title) ? q.name : q.title) : "";

        if (_routine != null) StopCoroutine(_routine);
        _routine = StartCoroutine(ShowRoutine());
    }

    // Show an arbitrary banner (not tied to a quest), e.g. "Portal Open!".
    public void ShowMessage(string title, string subtitle)
    {
        if (_root == null) Start();
        if (_root == null) { Debug.LogWarning("[QuestToast] ShowMessage called but _root is null."); return; }

        if (_titleLabel != null) _titleLabel.text = title ?? "";
        if (_questLabel != null) _questLabel.text = subtitle ?? "";

        if (_routine != null) StopCoroutine(_routine);
        _routine = StartCoroutine(ShowRoutine());
    }

    // Manual context-menu test button — right-click the QuestToast component header → Test Toast.
    [ContextMenu("Test Toast")]
    private void TestToast()
    {
        if (_root == null) Start();
        if (_titleLabel != null) _titleLabel.text = "Quest Completed!";
        if (_questLabel != null) _questLabel.text = "Test Quest";
        if (_routine != null) StopCoroutine(_routine);
        _routine = StartCoroutine(ShowRoutine());
    }

    private IEnumerator ShowRoutine()
    {
        if (verboseLogging) Debug.Log("[QuestToast] Playing toast animation");

        _root.style.display = DisplayStyle.Flex;
        _root.style.opacity = 0f;
        // One frame so layout resolves before animating.
        yield return null;

        yield return Fade(0f, 1f, fadeInSeconds);
        yield return new WaitForSeconds(holdSeconds);
        yield return Fade(1f, 0f, fadeOutSeconds);

        _root.style.display = DisplayStyle.None;
        _routine = null;
    }

    private IEnumerator Fade(float from, float to, float duration)
    {
        if (duration <= 0f) { _root.style.opacity = to; yield break; }
        float t = 0f;
        while (t < duration)
        {
            t += Time.unscaledDeltaTime;
            float v = Mathf.Lerp(from, to, Mathf.Clamp01(t / duration));
            _root.style.opacity = v;
            yield return null;
        }
        _root.style.opacity = to;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }
}
