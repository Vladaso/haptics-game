using UnityEngine;

public class Npc : MonoBehaviour, IInteractable
{
    [Header("Identity")]
    [Tooltip("Shown in the interaction prompt and dialog speaker label.")]
    public string displayName = "Stranger";

    [Tooltip("Max distance (meters) at which the player can start a dialog.")]
    public float interactionRadius = 2.5f;

    [Header("Quest (optional)")]
    [Tooltip("The quest this NPC owns. The dialog tree shown is picked based on this quest's current status.")]
    public Quest quest;

    [Header("Dialog Trees")]
    [Tooltip("Shown when the quest is NotStarted (or there is no quest). Typically the 'offer' conversation.")]
    public DialogTree dialogBeforeQuest;

    [Tooltip("Shown when the quest is Active. Typically the 'still working on it?' conversation.")]
    public DialogTree dialogDuringQuest;

    [Tooltip("Shown when the quest is Completed. Typically the 'thanks for your help' conversation.")]
    public DialogTree dialogAfterQuest;

    // IInteractable
    public string  PromptText        => $"talk to {displayName}";
    public Vector3 Position          => transform.position;
    public float   InteractionRadius => interactionRadius;
    public bool    IsAvailable       => true;

    private void OnEnable()  => Interactables.Register(this);
    private void OnDisable() => Interactables.Unregister(this);

    public void Interact(Transform interactor)
    {
        if (DialogController.Instance == null)
        {
            Debug.LogWarning($"[Npc] {displayName} tried to talk but DialogController is not initialised yet.");
            return;
        }
        DialogController.Instance.Open(this, interactor);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0f, 1f, 0.4f, 0.35f);
        Gizmos.DrawWireSphere(transform.position, interactionRadius);
    }
}
