using UnityEngine;

public class ResonancePulseVisual : MonoBehaviour
{
    private const int Segments = 96;
    private const int DustSpokeCount = 10;

    private LineRenderer compressionRing;
    private LineRenderer impactMarker;
    private LineRenderer[] dustSpokes;
    private Material lineMaterial;
    private Material meshMaterial;
    private Transform impactDisc;
    private Transform impactSlug;
    private Renderer impactDiscRenderer;
    private Renderer impactSlugRenderer;
    private Vector3 origin;
    private Color color;
    private float maxRadius;
    private float duration;
    private float elapsed;

    public void Play(Vector3 pulseOrigin, float radius, Color signalColor, float lifetime)
    {
        origin = pulseOrigin + Vector3.up * 0.08f;
        maxRadius = Mathf.Clamp(radius, 0.8f, 2.4f);
        color = signalColor;
        duration = Mathf.Max(0.1f, lifetime);

        lineMaterial = new Material(FindLineShader());
        meshMaterial = CreateMeshMaterial(signalColor);

        compressionRing = CreateLine("Local Compression Ring", true, 0.045f);
        compressionRing.positionCount = Segments;

        impactMarker = CreateLine("Impact Source Stem", false, 0.06f);
        impactMarker.positionCount = 2;

        dustSpokes = new LineRenderer[DustSpokeCount];
        for (int i = 0; i < dustSpokes.Length; i++)
        {
            dustSpokes[i] = CreateLine($"Short Dust Ray {i + 1}", false, 0.026f);
            dustSpokes[i].positionCount = 2;
        }

        CreateImpactMeshes();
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
        float ringRadius = Mathf.SmoothStep(0.22f, maxRadius, Mathf.Clamp01(t * 1.25f));
        float ringAlpha = Mathf.Clamp01(1f - t * 1.4f) * 0.5f;
        UpdateRing(compressionRing, ringRadius, ringAlpha);

        float markerAlpha = Mathf.Clamp01(1f - t * 2f);
        impactMarker.SetPosition(0, origin + Vector3.up * 0.04f);
        impactMarker.SetPosition(1, origin + Vector3.up * Mathf.Lerp(1.05f, 0.2f, Mathf.Clamp01(t * 1.5f)));
        ApplyColor(impactMarker, markerAlpha);

        float dustLength = Mathf.Lerp(0.25f, 1.25f, Mathf.Clamp01(t * 1.6f));
        float dustAlpha = Mathf.Clamp01(1f - t * 1.7f) * 0.34f;
        for (int i = 0; i < dustSpokes.Length; i++)
        {
            float angle = (i / (float)dustSpokes.Length) * Mathf.PI * 2f + 0.18f;
            Vector3 direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            dustSpokes[i].SetPosition(0, origin + direction * 0.12f);
            dustSpokes[i].SetPosition(1, origin + direction * dustLength);
            ApplyColor(dustSpokes[i], dustAlpha);
        }

        if (impactDisc != null)
        {
            float discRadius = Mathf.Lerp(0.28f, 1.15f, Mathf.Clamp01(t * 1.4f));
            impactDisc.localScale = new Vector3(discRadius, 0.012f, discRadius);
        }

        if (impactSlug != null)
        {
            float slugHeight = Mathf.Lerp(0.42f, 0.08f, Mathf.Clamp01(t * 1.7f));
            impactSlug.position = origin + Vector3.up * Mathf.Lerp(0.34f, 0.11f, Mathf.Clamp01(t * 1.5f));
            impactSlug.localScale = new Vector3(0.18f, slugHeight, 0.18f);
        }

        float meshPulse = Mathf.Clamp01(1f - t * 1.35f);
        ApplyMeshColor(impactDiscRenderer, meshPulse * 0.9f);
        ApplyMeshColor(impactSlugRenderer, meshPulse * 1.4f);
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
        slug.transform.position = origin + Vector3.up * 0.34f;
        slug.transform.localScale = new Vector3(0.18f, 0.42f, 0.18f);
        impactSlug = slug.transform;
        impactSlugRenderer = slug.GetComponent<Renderer>();
        impactSlugRenderer.material = meshMaterial;
        Destroy(slug.GetComponent<Collider>());
    }

    private void ApplyMeshColor(Renderer targetRenderer, float intensity)
    {
        if (targetRenderer == null)
            return;

        Color visible = Color.Lerp(color * 0.35f, color, Mathf.Clamp01(intensity));
        targetRenderer.material.color = visible;
        targetRenderer.material.SetColor("_BaseColor", visible);
        targetRenderer.material.SetColor("_EmissionColor", color * Mathf.Max(0.02f, intensity));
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
        result.SetColor("_EmissionColor", signalColor * 0.9f);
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
