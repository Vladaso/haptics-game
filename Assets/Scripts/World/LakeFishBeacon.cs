using UnityEngine;

// Pulsing waypoint marker over a lake fish so the player can locate it from
// distance. Brightens when a player is nearby and hides when the fish is recovered.
public sealed class LakeFishBeacon : MonoBehaviour
{
    [SerializeField] private float visibleRadius = 60f;

    private Renderer beaconRenderer;
    private Renderer surfaceRenderer;
    private Material beaconMaterial;
    private Material surfaceMaterial;
    private ResonanceSource source;
    private Color baseColor = new Color(0.55f, 1f, 0.78f);
    private float nextPlayerCheckTime;
    private float cachedPlayerDistance = float.PositiveInfinity;

    public void Configure(GameObject beacon, GameObject surfaceCap)
    {
        if (beacon != null)
        {
            beaconRenderer = beacon.GetComponent<Renderer>();
            if (beaconRenderer != null) beaconMaterial = beaconRenderer.material;
        }
        if (surfaceCap != null)
        {
            surfaceRenderer = surfaceCap.GetComponent<Renderer>();
            if (surfaceRenderer != null) surfaceMaterial = surfaceRenderer.material;
        }
        source = GetComponent<ResonanceSource>();
    }

    private void Update()
    {
        bool hidden = (source != null && source.Recovered) || !ResonanceProbeController.IsLocalProbeRaised;
        if (hidden)
        {
            if (beaconRenderer != null) beaconRenderer.enabled = false;
            if (surfaceRenderer != null) surfaceRenderer.enabled = false;
            return;
        }

        if (beaconRenderer != null && !beaconRenderer.enabled) beaconRenderer.enabled = true;
        if (surfaceRenderer != null && !surfaceRenderer.enabled) surfaceRenderer.enabled = true;

        if (Time.time >= nextPlayerCheckTime)
        {
            nextPlayerCheckTime = Time.time + 0.25f;
            cachedPlayerDistance = FindNearestPlayerDistance();
        }

        float proximity = Mathf.Clamp01(1f - cachedPlayerDistance / visibleRadius);
        float pulse = 0.62f + 0.38f * Mathf.Sin(Time.time * 3.2f + transform.position.x * 0.12f);
        float emission = Mathf.Lerp(0.9f, 3.4f, proximity) * pulse;

        if (beaconMaterial != null)
        {
            beaconMaterial.SetColor("_EmissionColor", baseColor * emission);
            beaconMaterial.SetColor("_BaseColor", baseColor * (0.5f + 0.5f * proximity));
        }
        if (surfaceMaterial != null)
        {
            surfaceMaterial.SetColor("_EmissionColor", baseColor * (emission * 0.85f));
            surfaceMaterial.SetColor("_BaseColor", baseColor);
        }

        // Subtle scale heartbeat on the surface cap
        if (surfaceRenderer != null)
        {
            float s = 0.18f * (0.85f + 0.15f * pulse + 0.25f * proximity);
            surfaceRenderer.transform.localScale = new Vector3(s, 0.06f, s);
        }
    }

    private float FindNearestPlayerDistance()
    {
        PlayerMovement[] players = FindObjectsByType<PlayerMovement>(FindObjectsSortMode.None);
        float best = float.PositiveInfinity;
        Vector3 pos = transform.position;
        for (int i = 0; i < players.Length; i++)
        {
            if (players[i] == null) continue;
            float d = Vector3.Distance(pos, players[i].transform.position);
            if (d < best) best = d;
        }
        return best;
    }
}
