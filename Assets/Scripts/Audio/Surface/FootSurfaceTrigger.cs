using UnityEngine;

public class FootSurfaceTrigger : MonoBehaviour
{
    public SurfaceType CurrentTrigger { get; private set; }

    private void OnTriggerEnter(Collider other)
    {
        SurfaceTag tag = other.GetComponent<SurfaceTag>();
        if (tag != null && tag.surfaceType != null)
            CurrentTrigger = tag.surfaceType;
    }

    private void OnTriggerExit(Collider other)
    {
        SurfaceTag tag = other.GetComponent<SurfaceTag>();
        if (tag != null && tag.surfaceType == CurrentTrigger)
            CurrentTrigger = null;
    }
}