using UnityEngine;
using UnityEngine.UIElements;

public class DialogController : MonoBehaviour
{
    public static DialogController Instance { get; private set; }
    public static bool IsOpen { get; private set; }
    public OutlineQuestItem outlineQuestItem;

    private UIDocument _document;
    private VisualElement _root;
    private Label _speakerLabel;
    private Label _bodyLabel;
    private VisualElement _choicesContainer;

    private Npc _currentNpc;
    private Transform _currentPlayer;
    private DialogTree _currentTree;
    private int _currentNodeIndex = -1;

    // Player can walk this much *past* the NPC's interaction radius before the
    // dialog auto-closes. Keeps the dialog from snapping shut the instant the
    // player nudges at the edge of range.
    private const float ExitRangeBuffer = 1.5f;

    private bool _previousCursorVisible;
    private CursorLockMode _previousCursorLock;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
        IsOpen = false;
    }

    private void Awake()
    {
        outlineQuestItem = GameObject.Find("OutlineQuestScript").GetComponent<OutlineQuestItem>();
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;

        _document = GetComponent<UIDocument>();
        if (_document == null) { Debug.LogWarning("DialogController: missing UIDocument."); enabled = false; return; }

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
        if (_root == null) { enabled = false; return; }

        var sheet = Resources.Load<StyleSheet>("DialogStyle");
        if (sheet != null) _root.styleSheets.Add(sheet);
        else Debug.LogWarning("DialogController: DialogStyle stylesheet not found in Resources.");

        _speakerLabel     = _root.Q<Label>("SpeakerLabel");
        _bodyLabel        = _root.Q<Label>("DialogBody");
        _choicesContainer = _root.Q<VisualElement>("ChoicesContainer");

        if (_speakerLabel == null)     Debug.LogWarning("DialogController: SpeakerLabel not found.");
        if (_bodyLabel == null)        Debug.LogWarning("DialogController: DialogBody not found.");
        if (_choicesContainer == null) Debug.LogWarning("DialogController: ChoicesContainer not found.");

        SetVisible(false);
    }

    public void Open(Npc npc) => Open(npc, null);

    public void Open(Npc npc, Transform player)
    {
        if (npc == null) return;

        DialogTree tree = PickTreeFor(npc);
        if (tree == null || !tree.IsValid)
        {
            Debug.Log($"[DialogController] No dialog tree configured for {npc.displayName} in this quest state — skipping.");
            return;
        }

        _currentNpc       = npc;
        _currentPlayer    = player;
        _currentTree      = tree;
        _currentNodeIndex = 0;

        SetVisible(true);
        RenderCurrentNode();
    }

    private void Update()
    {
        if (!IsOpen) return;
        // Auto-close if the NPC was destroyed or the player walked away.
        if (_currentNpc == null) { Close(); return; }
        if (_currentPlayer == null) return;

        float maxDist = _currentNpc.InteractionRadius + ExitRangeBuffer;
        if ((_currentPlayer.position - _currentNpc.Position).sqrMagnitude > maxDist * maxDist)
            Close();
    }

    private DialogTree PickTreeFor(Npc npc)
    {
        if (npc.quest == null) return npc.dialogBeforeQuest;
        var status = QuestManager.Instance != null
            ? QuestManager.Instance.GetStatus(npc.quest)
            : QuestStatus.NotStarted;

        return status switch
        {
            QuestStatus.Completed  => npc.dialogAfterQuest  != null ? npc.dialogAfterQuest  : npc.dialogDuringQuest ?? npc.dialogBeforeQuest,
            QuestStatus.Active     => npc.dialogDuringQuest != null ? npc.dialogDuringQuest : npc.dialogBeforeQuest,
            _                      => npc.dialogBeforeQuest,
        };
    }

    private void RenderCurrentNode()
    {
        if (_currentTree == null || _currentNodeIndex < 0 || _currentNodeIndex >= _currentTree.nodes.Count)
        {
            Close();
            return;
        }

        DialogNode node = _currentTree.nodes[_currentNodeIndex];
        if (_speakerLabel != null) _speakerLabel.text = _currentNpc != null ? _currentNpc.displayName : "";
        if (_bodyLabel != null)    _bodyLabel.text    = node.text ?? "";

        if (_choicesContainer == null) return;
        _choicesContainer.Clear();

        // No choices defined = terminal node. Show a single "Goodbye" button that closes.
        // For multi-step paths, use explicit choices with nextNodeIndex set.
        if (node.choices == null || node.choices.Count == 0)
        {
            AddChoiceButton("Goodbye", Close);
            return;
        }

        foreach (var choice in node.choices)
        {
            var captured = choice;
            AddChoiceButton(string.IsNullOrEmpty(captured.label) ? "..." : captured.label,
                            () => OnChoiceSelected(captured));
        }
    }

    private void AddChoiceButton(string label, System.Action onClick)
    {
        var btn = new Button(() => onClick?.Invoke()) { text = label };
        btn.AddToClassList("dialog-choice");
        _choicesContainer.Add(btn);
    }

    private void OnChoiceSelected(DialogChoice choice)
    {
        // Run the action first so quest state updates before any UI follow-up.
        switch (choice.action)
        {
            case DialogActionType.GiveQuest:
                QuestManager.Instance?.StartQuest(choice.actionQuest);
                outlineQuestItem.OutlineObjects(choice.actionQuest);
                break;
            case DialogActionType.CompleteQuest:
                QuestManager.Instance?.CompleteQuest(choice.actionQuest);
                
                Debug.Log($"[DialogController] Quest '{choice.actionQuest?.title}' marked as complete by dialog choice.");
                break;
            case DialogActionType.EndDialog:
                Close();
                return;
        }

        if (choice.nextNodeIndex < 0 || choice.nextNodeIndex >= _currentTree.nodes.Count)
        {
            Close();
            return;
        }

        _currentNodeIndex = choice.nextNodeIndex;
        RenderCurrentNode();
    }

    public void Close()
    {
        _currentNpc       = null;
        _currentPlayer    = null;
        _currentTree      = null;
        _currentNodeIndex = -1;
        SetVisible(false);
    }

    private void SetVisible(bool visible)
    {
        if (IsOpen == visible) return;
        IsOpen = visible;

        if (visible)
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
            if (_choicesContainer != null) _choicesContainer.Clear();
        }

        if (_root != null)
        {
            _root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            _root.pickingMode   = visible ? PickingMode.Position : PickingMode.Ignore;
        }
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (IsOpen)
        {
            UnityEngine.Cursor.visible   = _previousCursorVisible;
            UnityEngine.Cursor.lockState = _previousCursorLock;
            IsOpen = false;
        }
    }
}
