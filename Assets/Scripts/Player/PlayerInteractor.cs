using FishNet.Object;
using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerInteractor : NetworkBehaviour
{
    [Tooltip("How often (seconds) we re-scan for the nearest interactable. 0.1s = 10Hz.")]
    [SerializeField] private float scanInterval = 0.1f;

    [Tooltip("Log scan results and interactions to the Console. Turn off when shipping.")]
    [SerializeField] private bool verboseLogging = false;

    private IInteractable _current;
    private float _nextScan;
    private bool _loggedOwnerActive;

    private void Update()
    {
        if (!IsOwner) return;

        if (verboseLogging && !_loggedOwnerActive)
        {
            _loggedOwnerActive = true;
            Debug.Log($"[PlayerInteractor] Active on owner. Interactables: {Interactables.All.Count}. " +
                      $"InteractionPrompt.Instance: {(InteractionPrompt.Instance != null ? "OK" : "NULL")}");
        }

        bool blocked = InGameMenuController.IsMenuOpen || QuestMenuController.IsOpen || DialogController.IsOpen || WorldMap.IsOpen;
        if (blocked)
        {
            if (_current != null)
            {
                _current = null;
                InteractionPrompt.Instance?.Show(null);
            }
            return;
        }

        if (Time.time >= _nextScan)
        {
            _nextScan = Time.time + scanInterval;
            IInteractable next = FindClosestInRange();
            if (!ReferenceEquals(next, _current))
            {
                _current = next;
                if (verboseLogging)
                    Debug.Log(_current != null
                        ? $"[PlayerInteractor] In range: {_current.PromptText}"
                        : "[PlayerInteractor] Out of range");
                InteractionPrompt.Instance?.Show(_current);
            }
        }

        if (_current != null && IsInteractPressed())
        {
            if (verboseLogging) Debug.Log($"[PlayerInteractor] Interact: {_current.PromptText}");
            _current.Interact(transform);
            // Collectables destroy themselves on Interact; drop the cached ref so we don't
            // re-show a stale prompt for one frame.
            _current = null;
            InteractionPrompt.Instance?.Show(null);
        }
    }

    private IInteractable FindClosestInRange()
    {
        IInteractable best = null;
        float bestSqr = float.PositiveInfinity;
        Vector3 me = transform.position;

        var all = Interactables.All;
        for (int i = 0; i < all.Count; i++)
        {
            IInteractable interactable = all[i];
            if (interactable == null) continue;
            // Unity-null check — list might still hold a destroyed component for one frame.
            if (interactable is UnityEngine.Object obj && obj == null) continue;
            if (!interactable.IsAvailable) continue;

            float sqr = (interactable.Position - me).sqrMagnitude;
            float r = interactable.InteractionRadius;
            if (sqr > r * r) continue;
            if (sqr < bestSqr) { bestSqr = sqr; best = interactable; }
        }
        return best;
    }

    private static bool IsInteractPressed()
    {
        bool kb = Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame;
        bool gp = Gamepad.current  != null && Gamepad.current.buttonNorth.wasPressedThisFrame;
        return kb || gp;
    }

    public override void OnStopClient()
    {
        base.OnStopClient();
        if (IsOwner) InteractionPrompt.Instance?.Show(null);
    }
}
