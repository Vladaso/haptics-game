using UnityEngine;

public class ResonancePulseVisual : MonoBehaviour
{
    private const int Segments = 96;
    private const int DustSpokeCount = 18;
    private const int EnergySparkCount = 12;
    private const int RingCount = 4;

    private LineRenderer[] rings;
    private LineRenderer impactMarker;
    private LineRenderer[] dustSpokes;
    private LineRenderer[] energySparks;
    private Transform[] sparkOrbiters;
    private Material lineMaterial;
    private Material meshMaterial;
    private Transform impactDisc;
    private Transform impactSlug;
    private Transform skyBeam;
    private Transform secondaryBeam;
    private Renderer impactDiscRenderer;
    private Renderer impactSlugRenderer;
    private Renderer skyBeamRenderer;
    private Renderer secondaryBeamRenderer;
    private Vector3 origin;
    private Color color;
    private float maxRadius;
    private float duration;
    private float elapsed;
    private float spinOffset;

    // ── Directional aim wedge (set via the directional Play overload) ──
    // When the probe fires, the scan is a focused cone in the aim direction. The default
    // pulse is radially symmetric, which hides that. These elements draw the cone explicitly:
    // two bright edge lines, a range-cap arc, and a sweep line that crosses the cone once.
    private bool directional;
    private Vector3 fanForward = Vector3.forward;
    private float focusHalfAngleDeg = 180f;
    private float wedgeLength = 4f;
    private LineRenderer[] coneEdges;
    private LineRenderer coneArc;
    private LineRenderer sweepLine;
    private const int ConeArcSegments = 24;

    /// Directional variant — draws an explicit aim wedge (cone) in <paramref name="forward"/>
    /// spanning <paramref name="focusAngleDeg"/>, so the surveyor can see exactly where (and
    /// how wide) the scan is focused. Used by the local probe; remote replays stay radial.
    public void Play(Vector3 pulseOrigin, float radius, Color signalColor, float lifetime, Vector3 forward, float focusAngleDeg)
    {
        Vector3 flat = Vector3.ProjectOnPlane(forward, Vector3.up);
        fanForward = flat.sqrMagnitude > 0.0001f ? flat.normalized : Vector3.forward;
        focusHalfAngleDeg = Mathf.Clamp(focusAngleDeg, 12f, 350f) * 0.5f;
        wedgeLength = Mathf.Clamp(radius, 2f, 8f);
        directional = focusHalfAngleDeg < 175f; // a near-360° focus is effectively omni
        Play(pulseOrigin, radius, signalColor, lifetime);
    }

    public void Play(Vector3 pulseOrigin, float radius, Color signalColor, float lifetime)
    {
        origin = pulseOrigin + Vector3.up * 0.08f;
        maxRadius = Mathf.Clamp(radius, 0.8f, 4.2f);
        color = signalColor;
        duration = Mathf.Max(0.1f, lifetime);
        spinOffset = Random.value * Mathf.PI * 2f;

        lineMaterial = new Material(FindLineShader());
        meshMaterial = CreateMeshMaterial(signalColor);

        // Multiple concentric rings expanding at staggered rates for layered shockwave look.
        rings = new LineRenderer[RingCount];
        for (int i = 0; i < RingCount; i++)
        {
            float width = i == 0 ? 0.07f : (i == 1 ? 0.045f : 0.028f);
            rings[i] = CreateLine($"Shockwave Ring {i + 1}", true, width);
            rings[i].positionCount = Segments;
        }

        impactMarker = CreateLine("Impact Source Stem", false, 0.09f);
        impactMarker.positionCount = 2;

        dustSpokes = new LineRenderer[DustSpokeCount];
        for (int i = 0; i < dustSpokes.Length; i++)
        {
            dustSpokes[i] = CreateLine($"Energy Spoke {i + 1}", false, 0.028f);
            dustSpokes[i].positionCount = 2;
        }

        // Bright energy sparks that radiate outward fast — gives the pulse a "snap" feel.
        energySparks = new LineRenderer[EnergySparkCount];
        sparkOrbiters = new Transform[EnergySparkCount];
        for (int i = 0; i < energySparks.Length; i++)
        {
            energySparks[i] = CreateLine($"Energy Spark {i + 1}", false, 0.038f);
            energySparks[i].positionCount = 2;

            GameObject orbiter = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            orbiter.name = $"Spark Pip {i + 1}";
            orbiter.transform.SetParent(transform, false);
            orbiter.transform.localScale = new Vector3(0.08f, 0.08f, 0.08f);
            orbiter.GetComponent<Renderer>().material = meshMaterial;
            Destroy(orbiter.GetComponent<Collider>());
            sparkOrbiters[i] = orbiter.transform;
        }

        CreateImpactMeshes();

        if (directional)
        {
            coneEdges = new LineRenderer[2];
            coneEdges[0] = CreateLine("Aim Cone Edge L", false, 0.055f);
            coneEdges[0].positionCount = 2;
            coneEdges[1] = CreateLine("Aim Cone Edge R", false, 0.055f);
            coneEdges[1].positionCount = 2;

            coneArc = CreateLine("Aim Cone Range Arc", false, 0.04f);
            coneArc.positionCount = ConeArcSegments + 1;

            sweepLine = CreateLine("Aim Cone Sweep", false, 0.07f);
            sweepLine.positionCount = 2;
        }

        UpdateVisuals(0.01f);
    }

    private void Update()
    {
        elapsed += Time.deltaTime;
        float t = Mathf.Clamp01(elapsed / duration);
        UpdateVisuals(t);

        if (elapsed >= duration)
            Destroy(gameObject);
    }

    private void OnDestroy()
    {
        if (lineMaterial != null)
            Destroy(lineMaterial);
        if (meshMaterial != null)
            Destroy(meshMaterial);
    }

    private LineRenderer CreateLine(string lineName, bool loop, float width)
    {
        GameObject go = new GameObject(lineName);
        go.transform.SetParent(transform, false);

        LineRenderer line = go.AddComponent<LineRenderer>();
        line.useWorldSpace = true;
        line.loop = loop;
        line.widthMultiplier = width;
        line.numCapVertices = 2;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.material = lineMaterial;
        return line;
    }

    private void UpdateVisuals(float t)
    {
        // Concentric rings at staggered phases — produces a layered shockwave.
        for (int i = 0; i < rings.Length; i++)
        {
            float phase = i / (float)rings.Length * 0.35f;
            float ringT = Mathf.Clamp01((t - phase) / Mathf.Max(0.01f, 1f - phase));
            float ringRadius = Mathf.SmoothStep(0.18f, maxRadius * (1f + i * 0.12f), Mathf.Clamp01(ringT * 1.3f));
            // In directional mode the rings are demoted to a faint "sensitivity footprint" so
            // the bright aim wedge reads as the focus.
            float ringAlpha = Mathf.Clamp01(1f - ringT * 1.5f) * (i == 0 ? 0.85f : 0.45f) * (directional ? 0.5f : 1f);
            UpdateRing(rings[i], ringRadius, ringAlpha);
        }

        // Impact stem rises and shrinks
        float markerAlpha = Mathf.Clamp01(1f - t * 1.8f);
        impactMarker.SetPosition(0, origin + Vector3.up * 0.04f);
        impactMarker.SetPosition(1, origin + Vector3.up * Mathf.Lerp(1.4f, 0.3f, Mathf.Clamp01(t * 1.5f)));
        ApplyColor(impactMarker, markerAlpha);

        // Radiating energy spokes
        float dustLength = Mathf.Lerp(0.25f, maxRadius * 1.1f, Mathf.Clamp01(t * 1.4f));
        float dustAlpha = Mathf.Clamp01(1f - t * 1.5f) * 0.5f;
        for (int i = 0; i < dustSpokes.Length; i++)
        {
            float angle;
            if (directional)
            {
                // Fan the spokes within the focus cone instead of a full circle.
                float a0 = Mathf.Atan2(fanForward.z, fanForward.x);
                float halfRad = focusHalfAngleDeg * Mathf.Deg2Rad;
                float u = dustSpokes.Length <= 1 ? 0.5f : i / (dustSpokes.Length - 1f);
                angle = a0 + Mathf.Lerp(-halfRad, halfRad, u);
            }
            else
            {
                angle = (i / (float)dustSpokes.Length) * Mathf.PI * 2f + 0.18f + spinOffset * 0.3f;
            }
            Vector3 direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            dustSpokes[i].SetPosition(0, origin + direction * 0.12f);
            dustSpokes[i].SetPosition(1, origin + direction * dustLength);
            ApplyColor(dustSpokes[i], dustAlpha);
        }

        // Energy sparks: bright pips that fly outward fast in the first half of the pulse
        float sparkT = Mathf.Clamp01(t * 1.8f);
        float sparkRadius = Mathf.Lerp(0.18f, maxRadius * 1.35f, sparkT);
        float sparkAlpha = Mathf.Clamp01(1f - t * 1.3f);
        for (int i = 0; i < energySparks.Length; i++)
        {
            float angle = (i / (float)energySparks.Length) * Mathf.PI * 2f + spinOffset + t * 1.4f;
            float arc = Mathf.Sin(t * Mathf.PI * 2f + i * 0.5f) * 0.15f;
            Vector3 dir = new Vector3(Mathf.Cos(angle + arc), 0f, Mathf.Sin(angle + arc));
            float pipHeight = Mathf.Lerp(0.35f, 0.06f, sparkT);
            Vector3 pipPos = origin + dir * sparkRadius + Vector3.up * pipHeight;
            energySparks[i].SetPosition(0, origin + dir * 0.2f + Vector3.up * 0.05f);
            energySparks[i].SetPosition(1, pipPos);
            ApplyColor(energySparks[i], sparkAlpha * 0.85f);

            if (sparkOrbiters[i] != null)
            {
                sparkOrbiters[i].position = pipPos;
                float pipScale = Mathf.Lerp(0.14f, 0.04f, sparkT);
                sparkOrbiters[i].localScale = new Vector3(pipScale, pipScale, pipScale);
                Renderer rr = sparkOrbiters[i].GetComponent<Renderer>();
                if (rr != null) ApplyMeshColor(rr, sparkAlpha);
            }
        }

        if (impactDisc != null)
        {
            float discRadius = Mathf.Lerp(0.32f, maxRadius * 0.95f, Mathf.Clamp01(t * 1.2f));
            impactDisc.localScale = new Vector3(discRadius, 0.012f, discRadius);
        }

        if (impactSlug != null)
        {
            float slugHeight = Mathf.Lerp(0.5f, 0.08f, Mathf.Clamp01(t * 1.6f));
            impactSlug.position = origin + Vector3.up * Mathf.Lerp(0.4f, 0.12f, Mathf.Clamp01(t * 1.5f));
            impactSlug.localScale = new Vector3(0.22f, slugHeight, 0.22f);
        }

        // Tall primary sky pillar — biggest visual change, visible from far away
        if (skyBeam != null)
        {
            float beamHeight = Mathf.Lerp(0.4f, 2.8f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t * 1.3f)));
            float beamWidth = Mathf.Lerp(0.18f, 0.04f, Mathf.Clamp01(t * 1.4f));
            skyBeam.position = origin + Vector3.up * (beamHeight * 0.5f);
            skyBeam.localScale = new Vector3(beamWidth, beamHeight * 0.5f, beamWidth);
            ApplyMeshColor(skyBeamRenderer, Mathf.Clamp01(1f - t * 1.4f));
        }

        // Faint outer sky pillar for halo effect
        if (secondaryBeam != null)
        {
            float beamHeight = Mathf.Lerp(0.6f, 2.4f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t * 0.9f)));
            float beamWidth = Mathf.Lerp(0.42f, 0.16f, Mathf.Clamp01(t * 1.1f));
            secondaryBeam.position = origin + Vector3.up * (beamHeight * 0.5f);
            secondaryBeam.localScale = new Vector3(beamWidth, beamHeight * 0.5f, beamWidth);
            ApplyMeshColor(secondaryBeamRenderer, Mathf.Clamp01(0.45f - t * 0.7f));
        }

        float meshPulse = Mathf.Clamp01(1f - t * 1.35f);
        ApplyMeshColor(impactDiscRenderer, meshPulse * 0.9f);
        ApplyMeshColor(impactSlugRenderer, meshPulse * 1.4f);

        if (directional)
            UpdateDirectional(t);
    }

    private void UpdateDirectional(float t)
    {
        Vector3 lift = Vector3.up * 0.06f;
        float grow = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t * 1.6f));
        float len = Mathf.Lerp(0.4f, wedgeLength, grow);
        float fade = Mathf.Clamp01(1f - t * 1.2f);

        Vector3 leftDir  = Quaternion.AngleAxis(-focusHalfAngleDeg, Vector3.up) * fanForward;
        Vector3 rightDir = Quaternion.AngleAxis( focusHalfAngleDeg, Vector3.up) * fanForward;

        // Bright boundary edges of the cone.
        if (coneEdges != null)
        {
            coneEdges[0].SetPosition(0, origin + lift);
            coneEdges[0].SetPosition(1, origin + leftDir * len + lift);
            ApplyColor(coneEdges[0], fade * 0.9f);
            coneEdges[1].SetPosition(0, origin + lift);
            coneEdges[1].SetPosition(1, origin + rightDir * len + lift);
            ApplyColor(coneEdges[1], fade * 0.9f);
        }

        // Range-cap arc spanning the cone at the current wedge length.
        if (coneArc != null)
        {
            for (int i = 0; i <= ConeArcSegments; i++)
            {
                float u = i / (float)ConeArcSegments;
                Vector3 dir = Quaternion.AngleAxis(Mathf.Lerp(-focusHalfAngleDeg, focusHalfAngleDeg, u), Vector3.up) * fanForward;
                coneArc.SetPosition(i, origin + dir * len + lift);
            }
            ApplyColor(coneArc, fade * 0.7f);
        }

        // A single sweep line that crosses the cone once, like a focused radar sweep.
        if (sweepLine != null)
        {
            float sweepU = Mathf.Clamp01(t * 1.25f);
            Vector3 dir = Quaternion.AngleAxis(Mathf.Lerp(-focusHalfAngleDeg, focusHalfAngleDeg, sweepU), Vector3.up) * fanForward;
            sweepLine.SetPosition(0, origin + lift);
            sweepLine.SetPosition(1, origin + dir * len + lift);
            ApplyColor(sweepLine, Mathf.Clamp01(fade * 1.1f));
        }
    }

    private void UpdateRing(LineRenderer line, float radius, float alpha)
    {
        ApplyColor(line, alpha);

        for (int i = 0; i < Segments; i++)
        {
            float angle = (i / (float)Segments) * Mathf.PI * 2f;
            Vector3 point = origin + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
            line.SetPosition(i, point);
        }
    }

    private void ApplyColor(LineRenderer line, float alpha)
    {
        Color visible = color;
        visible.a = Mathf.Clamp01(alpha);
        line.startColor = visible;
        line.endColor = visible;
    }

    private void CreateImpactMeshes()
    {
        GameObject disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        disc.name = "Seismic Impact Dust Disc";
        disc.transform.SetParent(transform, false);
        disc.transform.position = origin + Vector3.up * 0.012f;
        disc.transform.localScale = new Vector3(0.28f, 0.012f, 0.28f);
        impactDisc = disc.transform;
        impactDiscRenderer = disc.GetComponent<Renderer>();
        impactDiscRenderer.material = meshMaterial;
        Destroy(disc.GetComponent<Collider>());

        GameObject slug = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        slug.name = "Seismic Impact Source Marker";
        slug.transform.SetParent(transform, false);
        slug.transform.position = origin + Vector3.up * 0.4f;
        slug.transform.localScale = new Vector3(0.22f, 0.5f, 0.22f);
        impactSlug = slug.transform;
        impactSlugRenderer = slug.GetComponent<Renderer>();
        impactSlugRenderer.material = meshMaterial;
        Destroy(slug.GetComponent<Collider>());

        GameObject beam = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        beam.name = "Vertical Impulse Pillar";
        beam.transform.SetParent(transform, false);
        beam.transform.position = origin + Vector3.up * 0.4f;
        beam.transform.localScale = new Vector3(0.18f, 0.2f, 0.18f);
        skyBeam = beam.transform;
        skyBeamRenderer = beam.GetComponent<Renderer>();
        skyBeamRenderer.material = meshMaterial;
        Destroy(beam.GetComponent<Collider>());

        GameObject halo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        halo.name = "Sky Halo Pillar";
        halo.transform.SetParent(transform, false);
        halo.transform.position = origin + Vector3.up * 0.6f;
        halo.transform.localScale = new Vector3(0.42f, 0.3f, 0.42f);
        secondaryBeam = halo.transform;
        secondaryBeamRenderer = halo.GetComponent<Renderer>();
        secondaryBeamRenderer.material = meshMaterial;
        Destroy(halo.GetComponent<Collider>());
    }

    private void ApplyMeshColor(Renderer targetRenderer, float intensity)
    {
        if (targetRenderer == null)
            return;

        Color visible = Color.Lerp(color * 0.35f, color, Mathf.Clamp01(intensity));
        targetRenderer.material.color = visible;
        targetRenderer.material.SetColor("_BaseColor", visible);
        targetRenderer.material.SetColor("_EmissionColor", color * Mathf.Max(0.02f, intensity * 1.8f));
    }

    private static Material CreateMeshMaterial(Color signalColor)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null)
            shader = Shader.Find("Standard");

        Material result = new Material(shader);
        result.color = signalColor;
        result.SetColor("_BaseColor", signalColor);
        result.EnableKeyword("_EMISSION");
        result.SetColor("_EmissionColor", signalColor * 1.2f);
        return result;
    }

    private static Shader FindLineShader()
    {
        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null)
            shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null)
            shader = Shader.Find("Standard");
        return shader;
    }
}
