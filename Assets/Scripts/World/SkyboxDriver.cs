using UnityEngine;
using System.Collections.Generic;

[ExecuteAlways]
public class SkyboxDriver : MonoBehaviour
{
    [Header("Refs")]
    [SerializeField] private WorldClock worldClock;
    [SerializeField] private Light sunLight;
    [SerializeField] private Material skyboxMaterial;
    [SerializeField] private float sunYaw = 170f;

    private Material _runtimeSky;
    private readonly List<GameObject> godRayObjects = new();
    private float nextGodRayRefreshTime;
    private bool godRaysVisible = true;

    [Header("Zenith (sky overhead)")]
    [SerializeField] private Color zenithDay = new Color(0.30f, 0.55f, 0.90f);
    [SerializeField] private Color zenithDusk = new Color(0.18f, 0.22f, 0.45f);
    [SerializeField] private Color zenithNight = new Color(0.015f, 0.02f, 0.055f);

    [Header("Horizon")]
    [SerializeField] private Color horizonDay = new Color(0.75f, 0.85f, 0.95f);
    [SerializeField] private Color horizonDusk = new Color(0.95f, 0.55f, 0.30f);
    [SerializeField] private Color horizonNight = new Color(0.04f, 0.05f, 0.10f);

    [Header("Horizon Fog (sunset rim)")]
    [SerializeField] private Color fogDay = new Color(0.85f, 0.90f, 0.95f);
    [SerializeField] private Color fogDusk = new Color(1.00f, 0.45f, 0.18f);
    [SerializeField] private Color fogNight = new Color(0.05f, 0.06f, 0.12f);

    [Header("Ground")]
    [SerializeField] private Color groundDay = new Color(0.35f, 0.32f, 0.28f);
    [SerializeField] private Color groundNight = new Color(0.02f, 0.02f, 0.04f);

    [Header("Cloud Tint")]
    [SerializeField] private Color cloudDay = new Color(1.00f, 1.00f, 1.00f);
    [SerializeField] private Color cloudDusk = new Color(1.00f, 0.65f, 0.45f);
    [SerializeField] private Color cloudNight = new Color(0.10f, 0.10f, 0.18f);

    [Header("Sun Light Color")]
    [SerializeField] private Color sunColorDay = new Color(1.00f, 0.97f, 0.92f);
    [SerializeField] private Color sunColorDusk = new Color(1.00f, 0.50f, 0.25f);

    [Header("Scalars")]
    [SerializeField] private float exposureDay = 1.20f;
    [SerializeField] private float exposureDusk = 0.70f;
    [SerializeField] private float exposureNight = 0.05f;

    [SerializeField] private float fogDensityDay = 0.10f;
    [SerializeField] private float fogDensityDusk = 0.65f;
    [SerializeField] private float fogDensityNight = 0.20f;

    [SerializeField] private float atmosphereDay = 0.6f;
    [SerializeField] private float atmosphereDusk = 1.6f;
    [SerializeField] private float atmosphereNight = 0.4f;

    [SerializeField] private float saturationDay = 1.0f;
    [SerializeField] private float saturationDusk = 1.15f;
    [SerializeField] private float saturationNight = 0.7f;

    [SerializeField] private float sunIntensityDay = 1.2f;
    [SerializeField] private float sunFlareIntensityDay = 0.08f;
    [SerializeField] private float sunFlareLengthDay = 0.28f;
    [SerializeField] private float cloudLightIntensityDay = 2.4f;
    [SerializeField] private float cloudLightIntensityNight = 0.12f;

    void OnEnable()
    {
        if (skyboxMaterial != null)
        {
            _runtimeSky = new Material(skyboxMaterial);
            RenderSettings.skybox = _runtimeSky;
        }
    }

    void Update()
    {
        if (worldClock == null || sunLight == null || _runtimeSky == null) return;

        float t = worldClock.TimeOfDay;

        // Sun rotation
        sunLight.transform.rotation = Quaternion.Euler((t * 360f) - 90f, sunYaw, 0f);

        // sunHeight: -1 (midnight) → 0 (horizon) → +1 (noon)
        float sunHeight = Mathf.Sin(t * Mathf.PI * 2f - Mathf.PI * 0.5f);

        // Phase weights
        float duskW = Mathf.Clamp01(1f - Mathf.Abs(sunHeight) / 0.35f);
        float dayW = Mathf.Clamp01((sunHeight - 0.05f) / 0.30f) * (1f - duskW);
        float nightW = Mathf.Clamp01((-sunHeight - 0.05f) / 0.30f) * (1f - duskW);
        float sum = dayW + duskW + nightW;
        if (sum > 0.0001f) { dayW /= sum; duskW /= sum; nightW /= sum; }

        // Skybox
        _runtimeSky.SetColor("_ZenithColor", Blend(zenithDay, zenithDusk, zenithNight, dayW, duskW, nightW));
        _runtimeSky.SetColor("_HorizonColor", Blend(horizonDay, horizonDusk, horizonNight, dayW, duskW, nightW));
        _runtimeSky.SetColor("_HorizonFogColor", Blend(fogDay, fogDusk, fogNight, dayW, duskW, nightW));
        _runtimeSky.SetColor("_GroundColor", Color.Lerp(groundNight, groundDay, Mathf.Clamp01(sunHeight * 2f + 0.5f)));
        _runtimeSky.SetColor("_CloudTint", Blend(cloudDay, cloudDusk, cloudNight, dayW, duskW, nightW));

        _runtimeSky.SetFloat("_SkyExposure", Blend(exposureDay, exposureDusk, exposureNight, dayW, duskW, nightW));
        _runtimeSky.SetFloat("_HorizonFogDensity", Blend(fogDensityDay, fogDensityDusk, fogDensityNight, dayW, duskW, nightW));
        _runtimeSky.SetFloat("_AtmosphereThickness", Blend(atmosphereDay, atmosphereDusk, atmosphereNight, dayW, duskW, nightW));
        _runtimeSky.SetFloat("_SkySaturation", Blend(saturationDay, saturationDusk, saturationNight, dayW, duskW, nightW));
        ApplySunFlareControls(sunHeight, dayW, duskW, nightW);

        // Sun light
        float sunUp = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.02f, 0.34f, sunHeight));
        sunLight.color = Color.Lerp(sunColorDusk, sunColorDay, sunUp);
        sunLight.intensity = sunIntensityDay * sunUp;
        sunLight.enabled = sunLight.intensity > 0.001f;
        SetGodRaysVisible(sunUp > 0.035f);
    }

    private void ApplySunFlareControls(float sunHeight, float dayW, float duskW, float nightW)
    {
        float sunVisible = sunHeight > 0.02f
            ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.02f, 0.22f, sunHeight))
            : 0f;
        SetSkyFloat("_SunFlareIntensity", sunFlareIntensityDay * sunVisible);
        SetSkyFloat("_SunFlareLength", sunFlareLengthDay * sunVisible);
        SetSkyFloat("_SunHaze", Mathf.Lerp(0f, 0.12f, sunVisible));
        SetSkyFloat("_SunSize", Mathf.Lerp(0f, 0.05f, sunVisible));
        SetSkyFloat("_SunFlareRayCount", sunVisible > 0.01f ? 8f : 0f);
        SetSkyFloat("_SunConvergence", sunVisible > 0.01f ? 4f : 0f);
        SetSkyFloat("_CloudLightIntensity", sunVisible > 0f
            ? Blend(cloudLightIntensityDay, cloudLightIntensityDay * 0.42f, cloudLightIntensityNight, dayW, duskW, nightW)
            : 0f);
    }

    private void SetSkyFloat(string property, float value)
    {
        if (_runtimeSky.HasProperty(property))
            _runtimeSky.SetFloat(property, value);
    }

    private void SetGodRaysVisible(bool visible)
    {
        if (Time.time >= nextGodRayRefreshTime || godRayObjects.Count == 0)
        {
            RefreshGodRayObjects();
            nextGodRayRefreshTime = Time.time + 3f;
        }

        if (godRaysVisible == visible)
            return;

        godRaysVisible = visible;
        for (int i = 0; i < godRayObjects.Count; i++)
        {
            GameObject go = godRayObjects[i];
            if (go != null)
                go.SetActive(visible);
        }
    }

    private void RefreshGodRayObjects()
    {
        godRayObjects.Clear();
        Transform[] transforms = FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < transforms.Length; i++)
        {
            Transform t = transforms[i];
            if (t != null && t.name.IndexOf("GodRays", System.StringComparison.OrdinalIgnoreCase) >= 0)
                godRayObjects.Add(t.gameObject);
        }
    }

    static Color Blend(Color day, Color dusk, Color night, float dW, float duW, float nW)
        => day * dW + dusk * duW + night * nW;

    static float Blend(float day, float dusk, float night, float dW, float duW, float nW)
        => day * dW + dusk * duW + night * nW;
}
