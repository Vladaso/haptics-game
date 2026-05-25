using UnityEngine;

public class FootSurfaceTrigger : MonoBehaviour
{
    // True when the player is currently inside a water surface trigger.
    public static bool IsPlayerInWater { get; private set; }

    public SurfaceType CurrentTrigger { get; private set; }

    private void OnTriggerEnter(Collider other)
    {
        SurfaceTag tag = other.GetComponent<SurfaceTag>();
        if (tag != null && tag.surfaceType != null)
        {
            CurrentTrigger = tag.surfaceType;
            if (CurrentTrigger.isWater)
                IsPlayerInWater = true;
        }
    }

    private void OnTriggerExit(Collider other)
    {
        SurfaceTag tag = other.GetComponent<SurfaceTag>();
        if (tag != null && tag.surfaceType == CurrentTrigger)
        {
            if (CurrentTrigger.isWater)
                IsPlayerInWater = false;
            CurrentTrigger = null;
        }
    }

    private void OnDisable()
    {
        IsPlayerInWater = false;
        CurrentTrigger = null;
    }
}