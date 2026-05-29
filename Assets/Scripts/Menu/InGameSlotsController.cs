using UnityEngine;
using UnityEngine.UIElements;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public class InGameSlotsController : MonoBehaviour
{
    public static InGameSlotsController Instance { get; private set; }

    private VisualElement _root;
    private readonly VisualElement[] _slots = new VisualElement[3];
    private int _activeSlot;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        UIDocument doc = GetComponent<UIDocument>();
        if (doc == null) { enabled = false; return; }

        _root = doc.rootVisualElement;
        if (_root == null) { enabled = false; return; }

        SetPickingIgnore(_root);

        for (int i = 0; i < _slots.Length; i++)
            _slots[i] = _root.Q<VisualElement>($"Slot{i}");
    }

    private void Update()
    {
        if (_root == null)
            return;

        bool blocked = InGameMenuController.IsMenuOpen
                    || QuestMenuController.IsOpen
                    || GameConnectionMode.HostingWithoutClient;

        _root.style.display = blocked ? DisplayStyle.None : DisplayStyle.Flex;

        if (!blocked)
            HandleSlotInput();
    }

    private void HandleSlotInput()
    {
#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current == null) return;
        if (Keyboard.current.digit1Key.wasPressedThisFrame) SelectSlot(0);
        else if (Keyboard.current.digit2Key.wasPressedThisFrame) SelectSlot(1);
        else if (Keyboard.current.digit3Key.wasPressedThisFrame) SelectSlot(2);
#else
        if (Input.GetKeyDown(KeyCode.Alpha1)) SelectSlot(0);
        else if (Input.GetKeyDown(KeyCode.Alpha2)) SelectSlot(1);
        else if (Input.GetKeyDown(KeyCode.Alpha3)) SelectSlot(2);
#endif
    }

    // Call to highlight a different slot (e.g. from scroll wheel or number keys)
    public void SelectSlot(int index)
    {
        if (index < 0 || index >= _slots.Length) return;

        if (_slots[_activeSlot] != null)
            _slots[_activeSlot].RemoveFromClassList("slot--active");

        _activeSlot = index;

        if (_slots[_activeSlot] != null)
            _slots[_activeSlot].AddToClassList("slot--active");
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private static void SetPickingIgnore(VisualElement element)
    {
        element.pickingMode = PickingMode.Ignore;
        foreach (VisualElement child in element.Children())
            SetPickingIgnore(child);
    }
}
