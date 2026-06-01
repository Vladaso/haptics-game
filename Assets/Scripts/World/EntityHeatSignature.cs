using UnityEngine;

/// <summary>
/// Heat / signal signature drawn over a tracked entity, visible only while
/// ResonanceVisionMode is active. Two elements give a clear "thermal blob" read
/// without recolouring the whole scene:
///
///   1. A vertical glowing beam (colour + height encode state intensity).
///   2. A horizontal ground hot-spot ring at the entity's feet (pulses).
///
/// Colour by kind / state:
///   Calm prey    cyan-white   Alert prey  yellow   Panic prey  orange-red
///   Predator     deep red     Companion   blue      Player      magenta
///   Source       material signal colour
///
/// Additive-style bright material so the signatures pop against the (only mildly
/// tinted) colourful world. No shader code, no prefab. Auto-attached by
/// ResonanceVisionBootstrap.
/// </summary>
public sealed class EntityHeatSignature : MonoBehaviour
{
    public enum Kind { PreyAnimal, Predator, Companion, Player, ResonanceSource }

    public Kind  kind = Kind.PreyAnimal;
    public float baseHeight = 2.0f;
    public float beamWidth  = 0.30f;

    private const int RingSegments = 28;

    private LineRenderer beam;
    private LineRenderer ring;
    private Material     beamMat;
    private Material     ringMat;
    private Transform    root;

    private AnimalEcosystemDemoAgent agent;
    private ResonanceSource          source;

    private void Awake()
    {
        agent  = GetComponent<AnimalEcosystemDemoAgent>();
        source = GetComponent<ResonanceSource>();

        root = new GameObject("HeatSignature").transform;
        root.SetParent(transform, false);
        root.localPosition = Vector3.zero;

        Shader sh = FindShader();
        beamMat = new Material(sh);
        ringMat = new Material(sh);

        // Vertical beam
        beam = new GameObject("Beam").AddComponent<LineRenderer>();
        beam.transform.SetParent(root, false);
        beam.useWorldSpace   = false;
        beam.positionCount   = 2;
        beam.widthMultiplier = beamWidth;
        beam.numCapVertices  = 4;
        beam.material        = beamMat;
        beam.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        beam.receiveShadows  = false;
        beam.alignment       = LineAlignment.View; // always face camera → reads as a flat glow

        // Ground hot-spot ring
        ring = new GameObject("GroundSpot").AddComponent<LineRenderer>();
        ring.transform.SetParent(root, false);
        ring.useWorldSpace   = false;
        ring.loop            = true;
        ring.positionCount   = RingSegments;
        ring.widthMultiplier = 0.12f;
        ring.numCapVertices  = 2;
        ring.material        = ringMat;
        ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ring.receiveShadows  = false;

        SetVisible(false);
    }

    private void OnDestroy()
    {
        if (beamMat != null) Destroy(beamMat);
        if (ringMat != null) Destroy(ringMat);
    }

    private void Update()
    {
        bool visible = ResonanceVisionMode.IsActive;
        SetVisible(visible);
        if (!visible) return;
        UpdateSignature();
    }

    private void SetVisible(bool v)
    {
        if (beam != null && beam.enabled != v) beam.enabled = v;
        if (ring != null && ring.enabled != v) ring.enabled = v;
    }

    private void UpdateSignature()
    {
        Color color;
        float height  = baseHeight;
        float pulseHz = 1.2f;

        switch (kind)
        {
            case Kind.Predator:
                color = new Color(1f, 0.16f, 0.16f); height = baseHeight * 1.7f; pulseHz = 3.0f; break;
            case Kind.Companion:
                color = new Color(0.45f, 0.8f, 1f);  height = baseHeight * 1.0f; pulseHz = 1.4f; break;
            case Kind.Player:
                color = new Color(1f, 0.35f, 1f);    height = baseHeight * 1.5f; pulseHz = 1.0f; break;
            case Kind.ResonanceSource:
                color = source != null ? source.Profile.SignalColor : Color.cyan;
                height = baseHeight * 0.8f; pulseHz = 0.7f; break;
            case Kind.PreyAnimal:
            default:
            {
                float fear = agent != null ? agent.Fear : 0f;
                if (fear < 0.20f)      { color = new Color(0.55f, 1f, 1f);   pulseHz = 0.8f; }
                else if (fear < 0.50f) { color = new Color(1f, 0.95f, 0.25f); pulseHz = 1.7f; }
                else                   { color = new Color(1f, 0.40f, 0.12f); pulseHz = 3.3f; }
                height = baseHeight * (0.8f + fear * 0.9f);
                break;
            }
        }

        float t = Mathf.PingPong(Time.unscaledTime * pulseHz, 1f);

        // Heat beam: bright core fading to translucent tip.
        beam.SetPosition(0, new Vector3(0f, 0.1f, 0f));
        beam.SetPosition(1, new Vector3(0f, height, 0f));
        Color core = color; core.a = Mathf.Lerp(0.75f, 1f, t);
        Color tip  = color; tip.a  = 0.05f;
        beam.startColor = core;
        beam.endColor   = tip;
        beam.widthMultiplier = beamWidth * (0.85f + t * 0.4f);

        // Ground ring: a unified "sonar ping" that grows outward and resets — this
        // merges the old heat hot-spot and audio-ping into one effect. Faster ping
        // rate for agitated animals / predators.
        float ring01    = Mathf.Repeat(Time.unscaledTime * (0.45f + pulseHz * 0.22f), 1f);
        float radius    = Mathf.Lerp(0.35f, 2.8f, ring01);
        float ringAlpha = (1f - ring01) * 0.7f;
        Color ringC = color; ringC.a = ringAlpha;
        ring.startColor = ringC;
        ring.endColor   = ringC;
        for (int i = 0; i < RingSegments; i++)
        {
            float a = (i / (float)RingSegments) * Mathf.PI * 2f;
            ring.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, 0.06f, Mathf.Sin(a) * radius));
        }
    }

    private static Shader FindShader()
    {
        // Prefer an additive/unlit shader for the glow look.
        Shader s = Shader.Find("Sprites/Default");
        if (s == null) s = Shader.Find("Universal Render Pipeline/Unlit");
        if (s == null) s = Shader.Find("Unlit/Color");
        return s;
    }
}
