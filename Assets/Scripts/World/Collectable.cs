using UnityEngine;

// Drop this on any pickup item (branches, stones, fish, berries, etc.).
// While the linked quest is Active, pressing E in range adds progress and destroys this GameObject.
public class Collectable : MonoBehaviour, IInteractable
{
    [Header("Identity")]
    [Tooltip("Shown in the prompt: 'Press E to collect {displayName}'.")]
    public string displayName = "Branch";

    [Tooltip("Max distance (meters) at which the player can pick this up.")]
    public float interactionRadius = 2f;

    [Header("Quest contribution")]
    [Tooltip("Quest this contributes progress to. Leave null for a 'flavour' pickup that just despawns.")]
    public Quest quest;

    [Min(1)]
    [Tooltip("How much progress this pickup gives (usually 1).")]
    public int amount = 1;

    [Tooltip("If on, the pickup is only visible/usable while the quest is Active. Off = always usable.")]
    public bool requireQuestActive = true;

    // IInteractable
    public string  PromptText        => $"collect {displayName}";
    public Vector3 Position          => transform.position;
    public float   InteractionRadius => interactionRadius;

    public bool IsAvailable
    {
        get
        {
            if (!requireQuestActive) return true;
            if (quest == null)       return true;
            return QuestManager.Instance != null
                && QuestManager.Instance.GetStatus(quest) == QuestStatus.Active;
        }
    }

    private void OnEnable()  {
 
        Interactables.Register(this);
        }
    private void OnDisable() => Interactables.Unregister(this);

    public void Interact(Transform interactor)
    {
        if (!IsAvailable) return;
        if (quest != null) QuestManager.Instance?.AddProgress(quest, amount);
        Destroy(gameObject);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.8f, 0.2f, 0.35f);
        Gizmos.DrawWireSphere(transform.position, interactionRadius);
    }
}
