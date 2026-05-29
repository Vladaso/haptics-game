using System.Collections.Generic;
using FishNet;
using FishNet.Object;
using UnityEngine;

// Creates and manages world-space probe visuals on remote players' NetworkObjects.
// Driven entirely by ProbeStateBroadcast messages — no NetworkBehaviour on the
// player prefab is required.

public static class RemoteProbeVisual
{
    private static readonly Dictionary<int, GameObject> visualsByNetObjectId = new();

    private static readonly Color ColorPulse = new Color(0.25f, 0.8f, 1f);
    private static readonly Color ColorAssay = new Color(0.9f, 0.78f, 0.2f);
    private static readonly Color ColorDepth = new Color(0.72f, 0.3f, 1f);

    public static void Apply(int netObjectId, bool raised, int mode)
    {
        if (!TryFindNetworkObject(netObjectId, out NetworkObject netObj))
            return;

        GameObject visual = EnsureVisual(netObjectId, netObj.transform);
        if (visual == null)
            return;

        visual.SetActive(raised);
        ApplyGlow(visual, ModeColor(mode));
    }

    private static bool TryFindNetworkObject(int netObjectId, out NetworkObject netObj)
    {
        netObj = null;
        if (InstanceFinder.ClientManager == null || InstanceFinder.ClientManager.Objects == null)
            return false;
        return InstanceFinder.ClientManager.Objects.Spawned.TryGetValue(netObjectId, out netObj);
    }

    private static GameObject EnsureVisual(int netObjectId, Transform parent)
    {
        if (visualsByNetObjectId.TryGetValue(netObjectId, out GameObject existing) && existing != null)
            return existing;

        // Clean stale dictionary entries.
        if (existing == null && visualsByNetObjectId.ContainsKey(netObjectId))
            visualsByNetObjectId.Remove(netObjectId);

        GameObject visual = BuildVisual(parent);
        visualsByNetObjectId[netObjectId] = visual;
        return visual;
    }

    private static Color ModeColor(int mode)
    {
        if (mode == 1) return ColorAssay;
        if (mode == 2) return ColorDepth;
        return ColorPulse;
    }

    private static void ApplyGlow(GameObject root, Color glow)
    {
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer r = renderers[i];
            if (r == null || !r.gameObject.CompareTag(GlowTag) && r.name != GlowMarkerName) continue;
            r.material.SetColor("_BaseColor", glow);
            r.material.SetColor("_EmissionColor", glow * 1.7f);
        }
    }

    private const string GlowTag = "Untagged";
    private const string GlowMarkerName = "_glow_part";

    private static GameObject BuildVisual(Transform parent)
    {
        if (parent == null) return null;

        GameObject root = new GameObject("World Resonance Surveyor (Remote)");
        root.transform.SetParent(parent, false);
        root.transform.localPosition = new Vector3(0.38f, 1.05f, 0.26f);
        root.transform.localRotation = Quaternion.Euler(74f, 0f, -14f);
        root.transform.localScale = Vector3.one * 0.82f;

        Material bronze = CreateMaterial(new Color(0.62f, 0.45f, 0.24f), 0f);
        Material dark = CreateMaterial(new Color(0.08f, 0.09f, 0.095f), 0f);
        Material conductor = CreateMaterial(new Color(0.84f, 0.72f, 0.42f), 0.15f);
        Material glow = CreateMaterial(ColorPulse, 1.7f);

        CreatePart(root.transform, PrimitiveType.Cylinder, "Insulated Hammer Handle", new Vector3(0f, -0.11f, 0f), new Vector3(0.032f, 0.43f, 0.032f), Vector3.zero, dark, false);
        CreatePart(root.transform, PrimitiveType.Cube, "Impulse Hammer Head", new Vector3(0f, 0.3f, 0f), new Vector3(0.24f, 0.08f, 0.1f), Vector3.zero, bronze, false);
        CreatePart(root.transform, PrimitiveType.Cube, GlowMarkerName, new Vector3(0f, 0.255f, -0.058f), new Vector3(0.13f, 0.036f, 0.012f), Vector3.zero, glow, true);
        CreatePart(root.transform, PrimitiveType.Cylinder, "Left Pulse Capacitor", new Vector3(-0.11f, 0.24f, 0.015f), new Vector3(0.024f, 0.074f, 0.024f), new Vector3(0f, 0f, 90f), conductor, false);
        CreatePart(root.transform, PrimitiveType.Cylinder, "Right Pulse Capacitor", new Vector3(0.11f, 0.24f, 0.015f), new Vector3(0.024f, 0.074f, 0.024f), new Vector3(0f, 0f, 90f), conductor, false);
        CreatePart(root.transform, PrimitiveType.Cylinder, "Contact Receiver Plate", new Vector3(0f, 0.39f, 0f), new Vector3(0.105f, 0.012f, 0.105f), Vector3.zero, bronze, false);
        CreatePart(root.transform, PrimitiveType.Cube, "Left Receiver Prong", new Vector3(-0.092f, 0.435f, 0f), new Vector3(0.024f, 0.115f, 0.024f), new Vector3(0f, 0f, -6f), conductor, false);
        CreatePart(root.transform, PrimitiveType.Cube, "Right Receiver Prong", new Vector3(0.092f, 0.435f, 0f), new Vector3(0.024f, 0.115f, 0.024f), new Vector3(0f, 0f, 6f), conductor, false);
        CreatePart(root.transform, PrimitiveType.Sphere, GlowMarkerName, new Vector3(0f, 0.48f, 0f), new Vector3(0.058f, 0.058f, 0.058f), Vector3.zero, glow, true);
        CreatePart(root.transform, PrimitiveType.Sphere, GlowMarkerName, new Vector3(-0.045f, 0.31f, -0.057f), new Vector3(0.016f, 0.016f, 0.016f), Vector3.zero, glow, true);
        CreatePart(root.transform, PrimitiveType.Sphere, GlowMarkerName, new Vector3(0f, 0.314f, -0.057f), new Vector3(0.016f, 0.016f, 0.016f), Vector3.zero, glow, true);
        CreatePart(root.transform, PrimitiveType.Sphere, GlowMarkerName, new Vector3(0.045f, 0.31f, -0.057f), new Vector3(0.016f, 0.016f, 0.016f), Vector3.zero, glow, true);

        root.SetActive(false);
        return root;
    }

    private static void CreatePart(Transform parent, PrimitiveType type, string name, Vector3 localPosition, Vector3 localScale, Vector3 localRotation, Material material, bool isGlow)
    {
        GameObject part = GameObject.CreatePrimitive(type);
        part.name = name;
        part.transform.SetParent(parent, false);
        part.transform.localPosition = localPosition;
        part.transform.localScale = localScale;
        part.transform.localRotation = Quaternion.Euler(localRotation);
        part.GetComponent<Renderer>().material = material;
        Object.Destroy(part.GetComponent<Collider>());
    }

    private static Material CreateMaterial(Color color, float emission)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        Material material = new Material(shader);
        material.color = color;
        material.SetColor("_BaseColor", color);
        if (emission > 0f)
        {
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", color * emission);
        }
        return material;
    }
}
