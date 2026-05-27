using FishNet.Object;
using UnityEngine;

public class FootSurfaceTrigger : MonoBehaviour
{
    // True when the LOCAL player is currently inside a water surface trigger.
    public static bool IsPlayerInWater { get; private set; }

    public SurfaceType CurrentTrigger { get; private set; }

    // Only the local owned player should update the shared static.
    private bool IsLocalPlayer()
    {
        NetworkObject nob = GetComponentInParent<NetworkObject>();
        return nob == null || nob.IsOwner;
    }

    private void OnTriggerEnter(Collider other)
    {
        SurfaceTag tag = other.GetComponent<SurfaceTag>();
        if (tag != null && tag.surfaceType != null)
        {
            CurrentTrigger = tag.surfaceType;
            if (CurrentTrigger.isWater && IsLocalPlayer())
                IsPlayerInWater = true;
        }
    }

    private void OnTriggerExit(Collider other)
    {
        SurfaceTag tag = other.GetComponent<SurfaceTag>();
        if (tag != null && tag.surfaceType == CurrentTrigger)
        {
            if (CurrentTrigger.isWater && IsLocalPlayer())
                IsPlayerInWater = false;
            CurrentTrigger = null;
        }
    }

    private void OnDisable()
    {
        if (IsLocalPlayer())
            IsPlayerInWater = false;
        CurrentTrigger = null;
    }
}