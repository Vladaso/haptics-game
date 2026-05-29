using System.Collections.Generic;
using UnityEngine;

[AddComponentMenu("Haptics Game/Water Zone")]
public sealed class WaterZone : MonoBehaviour
{
    private static readonly List<WaterZone> all = new();

    public static IReadOnlyList<WaterZone> All => all;

    [Tooltip("Fine-tune the surface Y level relative to the top of the collider. Positive moves it up.")]
    [SerializeField] private float surfaceYOffset = 0f;

    [Tooltip("How many units beyond the collider edge the 'near water' haptic fades in. " +
             "Set to 0 to disable nearness haptics entirely (only fire when inside).")]
    [SerializeField] [Range(0f, 30f)] private float nearHapticsRadius = 8f;

    private Collider zoneCollider;

    // 0 when inside; horizontal distance to the nearest edge when outside.
    public float HorizontalDistance(Vector3 position)
    {
        if (zoneCollider == null)
            return Vector3.Distance(new Vector3(position.x, 0f, position.z),
                                    new Vector3(transform.position.x, 0f, transform.position.z));

        if (zoneCollider.bounds.Contains(position))
            return 0f;

        Vector3 closest = zoneCollider.ClosestPoint(position);
        return Vector3.Distance(
            new Vector3(position.x, 0f, position.z),
            new Vector3(closest.x, 0f, closest.z));
    }

    public float SurfaceY
    {
        get
        {
            if (zoneCollider != null)
                return zoneCollider.bounds.max.y + surfaceYOffset;
            return transform.position.y + surfaceYOffset;
        }
    }

    // Nearest point on the water surface plane, clamped to the collider footprint.
    public Vector3 ClosestSurfacePoint(Vector3 position)
    {
        if (zoneCollider == null)
            return new Vector3(position.x, SurfaceY, position.z);

        Vector3 closest = zoneCollider.ClosestPoint(position);
        closest.y = SurfaceY;
        return closest;
    }

    public float NearHapticsRadius => nearHapticsRadius;

    public Bounds Bounds
    {
        get
        {
            if (zoneCollider != null)
                return zoneCollider.bounds;
            return new Bounds(transform.position, new Vector3(10f, 1f, 10f));
        }
    }

    // Returns true if the given world position is inside this zone's collider bounds.
    public bool ContainsPoint(Vector3 position)
    {
        if (zoneCollider == null)
            return false;
        return zoneCollider.bounds.Contains(position);
    }

    private void Awake()
    {
        zoneCollider = GetComponent<Collider>();
        if (zoneCollider == null)
        {
            BoxCollider box = gameObject.AddComponent<BoxCollider>();
            box.size = new Vector3(10f, 1f, 10f);
            zoneCollider = box;
        }
        zoneCollider.isTrigger = true;
    }

    private void OnEnable()
    {
        if (!all.Contains(this))
            all.Add(this);
    }

    private void OnDisable()
    {
        all.Remove(this);
    }

    private void OnDrawGizmos()
    {
        Collider col = GetComponent<Collider>();
        if (col == null)
            return;

        Bounds b = col.bounds;
        float surfaceY = b.max.y + surfaceYOffset;

        Gizmos.color = new Color(0.18f, 0.62f, 1f, 0.22f);
        Gizmos.DrawCube(b.center, b.size);
        Gizmos.color = new Color(0.18f, 0.62f, 1f, 0.75f);
        Gizmos.DrawWireCube(b.center, b.size);

        Vector3 surfaceCenter = new Vector3(b.center.x, surfaceY, b.center.z);
        Gizmos.color = new Color(0.42f, 0.88f, 1f, 0.65f);
        Gizmos.DrawWireCube(surfaceCenter, new Vector3(b.size.x, 0.02f, b.size.z));
    }

    private void OnDrawGizmosSelected()
    {
        Collider col = GetComponent<Collider>();
        if (col == null)
            return;

        Bounds b = col.bounds;
        float surfaceY = b.max.y + surfaceYOffset;
        Vector3 surfaceCenter = new Vector3(b.center.x, surfaceY, b.center.z);

        Gizmos.color = new Color(0.42f, 0.88f, 1f, 0.95f);
        Gizmos.DrawWireCube(surfaceCenter, new Vector3(b.size.x, 0.04f, b.size.z));

#if UNITY_EDITOR
        UnityEditor.Handles.color = new Color(0.42f, 0.88f, 1f, 0.95f);
        UnityEditor.Handles.Label(surfaceCenter + Vector3.up * 0.5f,
            $"WaterZone  surface Y: {surfaceY:0.00}  near radius: {nearHapticsRadius:0}m");
#endif
    }
}
