using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public class QuestMenuController : MonoBehaviour
{
    public static bool IsOpen { get; private set; }

    private UIDocument _document;
    private VisualElement _root;
    private VisualElement _questListContainer;
    private Label _detailTitle;
    private Label _detailDesc;
    private readonly List<VisualElement> _questItems = new();
    private readonly List<Quest> _currentQuests = new();
    private int _selectedIndex = -1;
    private bool _isOpen;
    private bool _previousCursorVisible;
    private CursorLockMode _previousCursorLock;

    private void Awake()
    {
        _document = GetComponent<UIDocument>();
        if (_document == null)
        {
            Debug.LogWarning("QuestMenuController: Missing UIDocument.");
            enabled = false;
            return;
        }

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
            Debug.LogWarning("QuestMenuController: rootVisualElement is null.");
            enabled = false;
            return;
        }

        var sheet = Resources.Load<StyleSheet>("QuestMenuStyle");
        if (sheet != null)
            _root.styleSheets.Add(sheet);
        else
            Debug.LogWarning("QuestMenuController: QuestMenuStyle stylesheet not found in Resources.");

        _questListContainer = _root.Q<VisualElement>("QuestList");
        _detailTitle        = _root.Q<Label>("QuestDetailTitle");
        _detailDesc         = _root.Q<Label>("QuestDetailDesc");

        if (_questListContainer == null) Debug.LogWarning("QuestMenuController: QuestList not found.");
        if (_detailTitle        == null) Debug.LogWarning("QuestMenuController: QuestDetailTitle not found.");
        if (_detailDesc         == null) Debug.LogWarning("QuestMenuController: QuestDetailDesc not found.");

        QuestManager.QuestStateChanged += OnQuestStateChanged;
        BuildQuestList();

        _root.style.display = DisplayStyle.None;
        _root.pickingMode   = PickingMode.Ignore;
    }

    private void OnDestroy()
    {
        QuestManager.QuestStateChanged -= OnQuestStateChanged;
        if (_isOpen)
        {
            UnityEngine.Cursor.visible   = _previousCursorVisible;
            UnityEngine.Cursor.lockState = _previousCursorLock;
        }
        if (IsOpen) IsOpen = false;
    }

    private void OnQuestStateChanged()
    {
        if (_questListContainer == null) return;
        BuildQuestList();
    }

    private void Update()
    {
        if (IsQuestKeyPressed() && !InGameMenuController.IsMenuOpen && !DialogController.IsOpen && !WorldMap.IsOpen)
        {
            ToggleMenu();
        }
        else if (_isOpen && (InGameMenuController.IsMenuOpen || DialogController.IsOpen))
        {
            SetVisible(false);
        }
    }

    private static bool IsQuestKeyPressed()
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null && Keyboard.current.tabKey.wasPressedThisFrame;
#else
        return Input.GetKeyDown(KeyCode.Tab);
#endif
    }

    private void ToggleMenu() => SetVisible(!_isOpen);

    private void SetVisible(bool visible)
    {
        if (_isOpen == visible) return;
        _isOpen = visible;
        IsOpen  = visible;

        if (visible)
        {
            _previousCursorVisible = UnityEngine.Cursor.visible;
            _previousCursorLock    = UnityEngine.Cursor.lockState;
            UnityEngine.Cursor.visible   = true;
            UnityEngine.Cursor.lockState = CursorLockMode.Confined;

            // Refresh on open in case quests changed while the menu was closed.
            BuildQuestList();

            if (_selectedIndex < 0 && _currentQuests.Count > 0)
                SelectQuest(0);
        }
        else if (!InGameMenuController.IsMenuOpen && !DialogController.IsOpen)
        {
            UnityEngine.Cursor.visible   = _previousCursorVisible;
            UnityEngine.Cursor.lockState = _previousCursorLock;
        }

        _root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        _root.pickingMode   = visible ? PickingMode.Position : PickingMode.Ignore;
    }

    private void BuildQuestList()
    {
        if (_questListContainer == null) return;
        _questListContainer.Clear();
        _questItems.Clear();
        _currentQuests.Clear();

        // Active quests first, then Completed.
        if (QuestManager.Instance != null)
        {
            foreach (var q in QuestManager.Instance.GetByStatus(QuestStatus.Active))    _currentQuests.Add(q);
            foreach (var q in QuestManager.Instance.GetByStatus(QuestStatus.Completed)) _currentQuests.Add(q);
        }

        if (_currentQuests.Count == 0)
        {
            var empty = new Label("No quests yet — go talk to someone.");
            empty.AddToClassList("quest-item-title");
            empty.style.opacity = 0.6f;
            empty.pickingMode = PickingMode.Ignore;
            _questListContainer.Add(empty);

            if (_detailTitle != null) _detailTitle.text = "";
            if (_detailDesc  != null) _detailDesc.text  = "";
            _selectedIndex = -1;
            return;
        }

        for (int i = 0; i < _currentQuests.Count; i++)
        {
            Quest q = _currentQuests[i];
            var item = new VisualElement();
            item.name = $"QuestItem_{i}";
            item.AddToClassList("quest-item");

            var status = QuestManager.Instance != null ? QuestManager.Instance.GetStatus(q) : QuestStatus.Active;
            bool isCompleted = status == QuestStatus.Completed;
            if (isCompleted) item.AddToClassList("quest-item--completed");

            var badge = new Label(isCompleted ? "✓ COMPLETED" : "QUEST");
            badge.AddToClassList("quest-item-badge");
            badge.pickingMode = PickingMode.Ignore;

            string baseTitle = string.IsNullOrEmpty(q.title) ? q.name : q.title;
            string titleText = baseTitle;
            if (!isCompleted && QuestManager.Instance != null && q.targetCount > 1)
            {
                int progress = QuestManager.Instance.GetProgress(q);
                int target   = QuestManager.Instance.GetTarget(q);
                titleText = $"{baseTitle}  ({progress}/{target})";
            }
            var title = new Label(titleText);
            title.AddToClassList("quest-item-title");
            title.pickingMode = PickingMode.Ignore;

            item.Add(badge);
            item.Add(title);

            int captured = i;
            item.AddManipulator(new Clickable(() => SelectQuest(captured)));

            _questItems.Add(item);
            _questListContainer.Add(item);
        }

        // Keep selection valid after refresh.
        if (_selectedIndex >= _currentQuests.Count) _selectedIndex = _currentQuests.Count - 1;
        if (_selectedIndex >= 0) SelectQuest(_selectedIndex);
    }

    private void SelectQuest(int index)
    {
        if (index < 0 || index >= _currentQuests.Count) return;

        if (_selectedIndex >= 0 && _selectedIndex < _questItems.Count)
            _questItems[_selectedIndex].RemoveFromClassList("quest-item--selected");

        _selectedIndex = index;
        if (index < _questItems.Count)
            _questItems[index].AddToClassList("quest-item--selected");

        Quest q = _currentQuests[index];
        if (_detailTitle != null) _detailTitle.text = string.IsNullOrEmpty(q.title) ? q.name : q.title;
        if (_detailDesc  != null)
        {
            string desc = q.description ?? "";
            if (QuestManager.Instance != null)
            {
                var status = QuestManager.Instance.GetStatus(q);
                if (status == QuestStatus.Completed)
                {
                    desc = $"<color=#96CD78>✓ Completed</color>\n\n{desc}";
                }
                else if (q.targetCount > 1)
                {
                    int progress = QuestManager.Instance.GetProgress(q);
                    int target   = QuestManager.Instance.GetTarget(q);
                    desc = $"Progress: {progress}/{target}\n\n{desc}";
                }
            }
            _detailDesc.text = desc;
        }
    }
}
