using UnityEngine;

public class PortalBehaviour : MonoBehaviour
{
    [SerializeField] private GameObject modalWindow;
    [SerializeField] private string playerTag = "Player";

    private void Start()
    {
        // Ensure this object has a collider set as trigger
        Collider collider = GetComponent<Collider>();
        if (collider != null)
        {
            collider.isTrigger = true;
        }
    }

    private void OnTriggerEnter(Collider collision)
    {
        // Check if the colliding object is the player
        if (collision.CompareTag(playerTag))
        {
            ActivatePortal();
        }
    }

    private void ActivatePortal()
    {
        ResonanceHapticBridge.Emit(new ResonanceHapticEvent(
            ResonanceHapticSemantic.Portal,
            ResonanceHapticPattern.Resonance,
            0.42f, 38f, 0.65f, 90));

        if (modalWindow != null)
        {
            modalWindow.SetActive(true);
        }
        else
        {
            Debug.LogWarning("PortalBehaviour: Modal window is not assigned!");
        }
    }
}
