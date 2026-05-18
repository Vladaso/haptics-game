using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public class QuestMenuController : MonoBehaviour
{
    public static bool IsOpen { get; private set; }

    private readonly struct QuestData
    {
        public readonly string Title;
        public readonly string Description;
        public QuestData(string title, string description) { Title = title; Description = description; }
    }

    private static readonly QuestData[] Quests =
    {
        new QuestData(
            "The Lost Amulet of Valdros",
            "Lorem ipsum dolor sit amet, consectetur adipiscing elit. Sed do eiusmod tempor incididunt ut labore et dolore magna aliqua. Ut enim ad minim veniam, quis nostrud exercitation ullamco laboris nisi ut aliquip ex ea commodo consequat. Duis aute irure dolor in reprehenderit in voluptate velit esse cillum dolore eu fugiat nulla pariatur."),
        new QuestData(
            "Shadows of the Ancient Keep",
            "Ut enim ad minima veniam, quis nostrum exercitationem ullam corporis suscipit laboriosam nisi ut aliquid ex ea commodi consequatur. Quis autem vel eum iure reprehenderit qui in ea voluptate velit esse quam nihil molestiae consequatur, vel illum dolorem eum fugiat quo voluptas nulla pariatur."),
        new QuestData(
            "The Merchant's Debt",
            "Neque porro quisquam est qui dolorem ipsum quia dolor sit amet, consectetur adipisci velit, sed quia non numquam eius modi tempora incidunt ut labore et dolore magnam aliquam quaerat voluptatem. Ut enim ad minima veniam, quis nostrum exercitationem ullam corporis suscipit laboriosam nisi ut aliquid."),
        new QuestData(
            "Whispers in the Dark Forest",
            "At vero eos et accusamus et iusto odio dignissimos ducimus qui blanditiis praesentium voluptatum deleniti atque corrupti quos dolores et quas molestias excepturi sint occaecati cupiditate non provident similique sunt in culpa qui officia deserunt mollitia animi id est laborum et dolorum fuga."),
        new QuestData(
            "The Sunken Temple of Varek",
            "Nam libero tempore, cum soluta nobis est eligendi optio cumque nihil impedit quo minus id quod maxime placeat facere possimus, omnis voluptas assumenda est, omnis dolor repellendus. Temporibus autem quibusdam et aut officiis debitis aut rerum necessitatibus saepe eveniet ut et voluptates repudiandae sint."),
    };

    private UIDocument _document;
    private VisualElement _root;
    private VisualElement _questListContainer;
    private Label _detailTitle;
    private Label _detailDesc;
    private readonly List<VisualElement> _questItems = new();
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

        // Hide immediately before Start() so there is no visible frame on startup.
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

        // Apply stylesheet programmatically — more reliable than a path-only <Style> tag in UXML.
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

        BuildQuestList();

        // Explicit hide — _isOpen starts false so SetVisible(false) would early-return without this.
        _root.style.display = DisplayStyle.None;
        _root.pickingMode   = PickingMode.Ignore;
    }

    private void Update()
    {
        if (IsQuestKeyPressed() && !InGameMenuController.IsMenuOpen)
        {
            ToggleMenu();
        }
        else if (_isOpen && InGameMenuController.IsMenuOpen)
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

    private void ToggleMenu()
    {
        SetVisible(!_isOpen);
    }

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

            if (_selectedIndex < 0 && Quests.Length > 0)
                SelectQuest(0);
        }
        else if (!InGameMenuController.IsMenuOpen)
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

        for (int i = 0; i < Quests.Length; i++)
        {
            var item = new VisualElement();
            item.name = $"QuestItem_{i}";
            item.AddToClassList("quest-item");

            var badge = new Label("QUEST");
            badge.AddToClassList("quest-item-badge");
            badge.pickingMode = PickingMode.Ignore;

            var title = new Label(Quests[i].Title);
            title.AddToClassList("quest-item-title");
            title.pickingMode = PickingMode.Ignore;

            item.Add(badge);
            item.Add(title);

            int capturedIndex = i;
            item.AddManipulator(new Clickable(() => SelectQuest(capturedIndex)));

            _questItems.Add(item);
            _questListContainer.Add(item);
        }
    }

    private void SelectQuest(int index)
    {
        if (index < 0 || index >= Quests.Length) return;

        if (_selectedIndex >= 0 && _selectedIndex < _questItems.Count)
            _questItems[_selectedIndex].RemoveFromClassList("quest-item--selected");

        _selectedIndex = index;
        _questItems[index].AddToClassList("quest-item--selected");

        if (_detailTitle != null) _detailTitle.text = Quests[index].Title;
        if (_detailDesc  != null) _detailDesc.text  = Quests[index].Description;
    }

    private void OnDestroy()
    {
        if (_isOpen)
        {
            UnityEngine.Cursor.visible   = _previousCursorVisible;
            UnityEngine.Cursor.lockState = _previousCursorLock;
        }

        if (IsOpen) IsOpen = false;
    }
}
