using UnityEngine;

/// <summary>
/// Braindance-style expanding ring rendered as a horizontal LineRenderer.
/// Used to visualise discrete in-world events such as an animal entering a
/// flee state, a predator's strike, or a scanner pulse — events that the
/// player otherwise senses only through the haptic device. The ring fades
/// linearly over its lifetime and self-destructs.
///
/// Usage:
///   SoundPropagationRing.Emit(worldPos, color, radius, lifetime);
///
/// Self-contained. No prefab required.
/// </summary>
public sealed class SoundPropagationRing : MonoBehaviour
{
    private const int Segments = 72;

    private LineRenderer line;
    private Material     mat;
    private Vector3      origin;
    private Color        baseColor;
    private float        maxRadius;
    private float        lifetime;
    private float        elapsed;
    private float        width;

    /// <summary>
    /// Spawn a ring at world position <paramref name="origin"/> that expands
    /// to <paramref name="radius"/> metres over <paramref name="lifetime"/>
    /// seconds, fading from full alpha to zero.
    /// </summary>
    public static SoundPropagationRing Emit(
        Vector3 origin, Color color, float radius = 9f, float lifetime = 1.4f, float width = 0.08f)
    {
        GameObject go = new GameObject("Sound Propagation Ring");
        SoundPropagationRing ring = go.AddComponent<SoundPropagationRing>();
        ring.Configure(origin, color, radius, lifetime, width);
        return ring;
    }

    public void Configure(Vector3 worldOrigin, Color color, float radius, float life, float ringWidth)
    {
        origin     = worldOrigin + Vector3.up * 0.08f;
        baseColor  = color;
        maxRadius  = Mathf.Max(0.5f, radius);
        lifetime   = Mathf.Max(0.1f, life);
        width      = ringWidth;

        line = gameObject.AddComponent<LineRenderer>();
        line.useWorldSpace        = true;
        line.loop                 = true;
        line.positionCount        = Segments;
        line.widthMultiplier      = width;
        line.numCapVertices       = 2;
        line.shadowCastingMode    = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows       = false;
        mat                       = new Material(FindShader());
        line.material             = mat;

        Apply(0f);
    }

    private void Update()
    {
        elapsed += Time.deltaTime;
        float t = Mathf.Clamp01(elapsed / lifetime);
        Apply(t);
        if (elapsed >= lifetime) Destroy(gameObject);
    }

    private void OnDestroy()
    {
        if (mat != null) Destroy(mat);
    }

    private void Apply(float t)
    {
        // Eased outward expansion (fast at start, slow at end) reads as a wavefront.
        float radius = Mathf.SmoothStep(0.2f, maxRadius, t);
        // Fade alpha to zero by end.
        float alpha = (1f - t) * 0.85f;
        Color c = baseColor;
        c.a = alpha;
        line.startColor = c;
        line.endColor   = c;
        line.widthMultiplier = width * (1f - t * 0.35f);

        for (int i = 0; i < Segments; i++)
        {
            float ang = (i / (float)Segments) * Mathf.PI * 2f;
            Vector3 p = origin + new Vector3(Mathf.Cos(ang) * radius, 0f, Mathf.Sin(ang) * radius);
            line.SetPosition(i, p);
        }
    }

    private static Shader FindShader()
    {
        Shader s = Shader.Find("Sprites/Default");
        if (s == null) s = Shader.Find("Universal Render Pipeline/Unlit");
        if (s == null) s = Shader.Find("Unlit/Color");
        return s;
    }

    // ── Convenience presets ────────────────────────────────────────────────────

    public static Color PreyAlarmColor    => new Color(1f, 0.78f, 0.30f, 1f);
    public static Color PredatorChargeColor => new Color(1f, 0.28f, 0.28f, 1f);
    public static Color ScannerColor      => new Color(0.4f, 0.95f, 1f, 1f);
    public static Color AnimalFootstepColor => new Color(0.6f, 1f, 0.8f, 1f);
}
