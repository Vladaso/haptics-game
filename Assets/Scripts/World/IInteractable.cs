using UnityEngine;

// Implemented by anything the player can press E on: NPCs, collectables, etc.
// PlayerInteractor scans Interactables.All each tick and picks the nearest available one.
public interface IInteractable
{
    // Verb phrase shown after "Press E to" in the prompt, e.g. "talk to Greta" or "collect Branch".
    string PromptText { get; }

    Vector3 Position { get; }
    float   InteractionRadius { get; }

    // If false, the prompt is suppressed and Interact() is ignored — e.g. a collectable whose
    // quest hasn't been accepted yet.
    bool IsAvailable { get; }

    // `interactor` is the player Transform that pressed E. Used by NPCs to track
    // distance for auto-closing dialog when the player walks away.
    void Interact(Transform interactor);
}
