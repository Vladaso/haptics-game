using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class EcosystemWaterInteractionController : MonoBehaviour
{
    private const int RippleCount = 18;

    private ParticleSystem rainImpactSystem;
    private LineRenderer[] rippleRings;
    private float[] rippleSeeds;
    private Material rippleMaterial;
    private Transform followCamera;
    private float cachedWaterLevel;
    private bool hasWaterLevel;
    private float nextWaterHapticTime;
    private Vector3 lastWaterSurfacePoint;
    private float lastWaterHorizontalDistance = float.PositiveInfinity;
    private float lastWaterContact;
    private float lastWaterVisibility;
    private bool lastWaterDetected;
    private bool lastWaterRaining;
    private bool lastPlayerInWater;
    private float lastNearHapticsRadius = 8f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (FindObjectsByType<EcosystemWaterInteractionController>(FindObjectsSortMode.None).Length > 0)
            return;

        new GameObject("Ecosystem Water Interaction Controller").AddComponent<EcosystemWaterInteractionController>();
    }

    private void Awake()
    {
        BuildRainImpactSystem();
        BuildRippleRings();
        Invoke(nameof(WarnIfNoZones), 2f);
    }

    private void WarnIfNoZones()
    {
        if (WaterZone.All.Count == 0)
            Debug.LogWarning("[EcosystemWaterInteractionController] No WaterZone components found in the scene. " +
                "Add a WaterZone component (with a trigger collider) to each water body to enable water haptics and ripples.");
    }

    private void Update()
    {
        followCamera = Camera.main != null ? Camera.main.transform : followCamera;
        UpdateWaterState();
        UpdateRainImpacts();
        UpdateRippleRings();
        ApplyWaterHaptics();
    }

    private void LateUpdate()
    {
        ApplyUnderwaterFog();
    }

    private void BuildRainImpactSystem()
    {
        rainImpactSystem = new GameObject("Rain Water Surface Impacts").AddComponent<ParticleSystem>();
        rainImpactSystem.transform.SetParent(transform, false);

        ParticleSystem.MainModule main = rainImpactSystem.main;
        main.loop = true;
        main.startLifetime = 0.55f;
        main.startSpeed = 0.02f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.09f, 0.26f);
        main.maxParticles = 520;
        main.simulationSpace = ParticleSystemSimulationSpace.World;

        ParticleSystem.EmissionModule emission = rainImpactSystem.emission;
        emission.rateOverTime = 0f;

        ParticleSystem.ShapeModule shape = rainImpactSystem.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(42f, 0.02f, 42f);

        ParticleSystem.ColorOverLifetimeModule color = rainImpactSystem.colorOverLifetime;
        color.enabled = true;
        Gradient gradient = new Gradient();
        gradient.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(0.62f, 0.86f, 1f), 0f),
                new GradientColorKey(new Color(0.80f, 0.95f, 1f), 1f)
            },
            new[]
            {
                new GradientAlphaKey(0.55f, 0f),
                new GradientAlphaKey(0f, 1f)
            });
        color.color = gradient;

        ParticleSystemRenderer renderer = rainImpactSystem.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.material = BuildImpactMaterial();
    }

    private void BuildRippleRings()
    {
        rippleMaterial = BuildRippleMaterial();
        rippleRings = new LineRenderer[RippleCount];
        rippleSeeds = new float[RippleCount];

        for (int i = 0; i < RippleCount; i++)
        {
            GameObject ring = new GameObject($"Rain Ripple Ring {i + 1:00}");
            ring.transform.SetParent(transform, false);
            LineRenderer line = ring.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.loop = true;
            line.positionCount = 32;
            line.widthMultiplier = 0.055f;
            line.material = rippleMaterial;
            line.enabled = false;
            rippleRings[i] = line;
            rippleSeeds[i] = Random.value;
        }
    }

    private void UpdateRainImpacts()
    {
        if (rainImpactSystem == null)
            return;

        if (!lastWaterRaining || !lastWaterDetected || lastWaterHorizontalDistance > 82f)
        {
            ParticleSystem.EmissionModule offEmission = rainImpactSystem.emission;
            offEmission.rateOverTime = 0f;
            return;
        }

        float weather = EcosystemEnvironmentField.WeatherIntensity;
        rainImpactSystem.transform.position = new Vector3(lastWaterSurfacePoint.x, cachedWaterLevel + 0.045f, lastWaterSurfacePoint.z);
        ParticleSystem.ShapeModule shape = rainImpactSystem.shape;
        float footprint = Mathf.Lerp(12f, 28f, weather);
        shape.scale = new Vector3(footprint, 0.02f, footprint);
        ParticleSystem.EmissionModule emission = rainImpactSystem.emission;
        emission.rateOverTime = Mathf.Lerp(48f, EcosystemEnvironmentField.WeatherState == EcosystemWeatherState.Storm ? 190f : 118f, weather);
        if (!rainImpactSystem.isPlaying)
            rainImpactSystem.Play();
    }

    private void UpdateRippleRings()
    {
        if (rippleRings == null || followCamera == null)
            return;

        float weather = lastWaterRaining ? EcosystemEnvironmentField.WeatherIntensity : 0f;
        int activeCount = Mathf.Clamp(Mathf.CeilToInt(Mathf.Lerp(0f, rippleRings.Length, lastWaterVisibility)), 0, rippleRings.Length);
        if (lastWaterRaining && lastWaterDetected)
            activeCount = Mathf.Max(activeCount, 5);

        for (int i = 0; i < rippleRings.Length; i++)
        {
            LineRenderer ring = rippleRings[i];
            if (ring == null)
                continue;

            bool enabled = lastWaterVisibility > 0.05f && i < activeCount;
            ring.enabled = enabled;
            if (!enabled)
                continue;

            float seed = rippleSeeds[i];
            float phase = Mathf.Repeat(Time.time * (0.34f + seed * 0.22f) + seed, 1f);
            float radius = Mathf.Lerp(0.35f, Mathf.Lerp(2.1f, 4.8f, Mathf.Max(lastWaterContact, weather)), phase);
            float alpha = Mathf.SmoothStep(0f, 1f, 1f - phase) * Mathf.Lerp(0.45f, 0.92f, lastWaterVisibility);
            float angle = seed * Mathf.PI * 2f;
            float radial = i == 0 ? 0f : Mathf.Lerp(0.8f, 6.0f, seed);
            Vector3 center = lastWaterSurfacePoint
                + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radial
                + new Vector3(Mathf.Sin(Time.time * 0.37f + seed * 6f), 0f, Mathf.Cos(Time.time * 0.31f + seed * 4f)) * 0.65f;
            center.y = cachedWaterLevel + 0.055f;
            DrawRing(ring, center, radius, alpha);
        }
    }

    [Tooltip("When on, prints once-per-second [Water] diagnostics to the console. " +
             "Off by default — it otherwise floods the console and buries real errors.")]
    [SerializeField] private bool verboseWaterLogging = false;

    private float nextWaterDebugTime;

    private void ApplyWaterHaptics()
    {
        if (followCamera == null || Time.time < nextWaterHapticTime)
            return;

        bool doDebug = verboseWaterLogging && Time.time >= nextWaterDebugTime;
        if (doDebug) nextWaterDebugTime = Time.time + 1f;

        if (!lastWaterDetected)
        {
            if (doDebug) Debug.Log("[Water] no water detected");
            return;
        }

        float submersion = lastPlayerInWater
            ? Mathf.Clamp01((cachedWaterLevel + 0.32f - followCamera.position.y) / 1.25f)
            : 0f;

        float nearRadius = Mathf.Max(1f, lastNearHapticsRadius);
        float nearSurface = lastNearHapticsRadius > 0f
            ? 1f - Mathf.Clamp01(lastWaterHorizontalDistance / nearRadius)
            : 0f;

        float rainOnWater = lastWaterRaining
            ? EcosystemEnvironmentField.WeatherIntensity * Mathf.Clamp01(1f - lastWaterHorizontalDistance / 70f)
            : 0f;

        float amplitude = Mathf.Clamp01(submersion * 0.62f + nearSurface * 0.18f + rainOnWater * 0.28f);

        if (doDebug) Debug.LogWarning($"[Water] inWater={lastPlayerInWater}  " +
            $"camY={followCamera.position.y:0.0}  surfaceY={cachedWaterLevel:0.0}  " +
            $"hDist={lastWaterHorizontalDistance:0.0}  submersion={submersion:0.00}  " +
            $"nearSurface={nearSurface:0.00}  amplitude={amplitude:0.00}");

        if (amplitude < 0.04f)
            return;

        float frequency = Mathf.Lerp(14f, 36f, Mathf.Max(submersion, rainOnWater));
        var hapticEvent = new ResonanceHapticEvent(
            ResonanceHapticSemantic.Water,
            ResonanceHapticPattern.Noise,
            amplitude,
            frequency,
            0.22f,
            30,
            Mathf.Clamp01(nearSurface + submersion + rainOnWater));

        bool emitted = lastPlayerInWater
            ? ResonanceHapticBridge.Emit(hapticEvent)
            : ResonanceHapticBridge.EmitAmbient(hapticEvent, 0.08f);

        if (doDebug) Debug.LogWarning($"[Water] emit attempt → emitted={emitted}  " +
            $"path={(lastPlayerInWater ? "explicit" : "ambient")}");

        if (emitted)
            nextWaterHapticTime = Time.time + Mathf.Lerp(0.38f, 0.14f, amplitude);
    }

    private void UpdateWaterState()
    {
        lastWaterRaining = IsRaining();

        lastPlayerInWater = FootSurfaceTrigger.IsPlayerInWater;
        lastNearHapticsRadius = 8f;

        lastWaterDetected = followCamera != null
            && (TryNearestWaterPoint(followCamera.position, out lastWaterSurfacePoint, out cachedWaterLevel, out lastWaterHorizontalDistance)
                || TryFallbackWaterPlane(followCamera.position, out lastWaterSurfacePoint, out cachedWaterLevel, out lastWaterHorizontalDistance));
        if (!lastWaterDetected)
        {
            hasWaterLevel = false;
            cachedWaterLevel = 0f;
            lastWaterHorizontalDistance = float.PositiveInfinity;
            lastWaterContact = 0f;
            lastWaterVisibility = 0f;
            lastPlayerInWater = false;
            return;
        }

        lastWaterContact = Mathf.Clamp01(1f - lastWaterHorizontalDistance / 7.5f);
        float rainVisibility = lastWaterRaining ? EcosystemEnvironmentField.WeatherIntensity * Mathf.Clamp01(1f - lastWaterHorizontalDistance / 70f) : 0f;
        float submersion = lastPlayerInWater
            ? Mathf.Clamp01((cachedWaterLevel + 0.22f - followCamera.position.y) / 1.1f)
            : 0f;
        lastWaterVisibility = Mathf.Clamp01(rainVisibility * 1.05f + lastWaterContact * 0.95f + submersion * 0.72f);
    }

    private static bool IsRaining()
    {
        return EcosystemEnvironmentField.WeatherState == EcosystemWeatherState.Rain
            || EcosystemEnvironmentField.WeatherState == EcosystemWeatherState.MistRain
            || EcosystemEnvironmentField.WeatherState == EcosystemWeatherState.Storm;
    }

    private static void DrawRing(LineRenderer line, Vector3 center, float radius, float alpha)
    {
        const int segments = 32;
        line.positionCount = segments;
        line.startColor = new Color(0.82f, 0.97f, 1f, alpha);
        line.endColor = new Color(0.82f, 0.97f, 1f, alpha);
        line.widthMultiplier = Mathf.Lerp(0.045f, 0.14f, alpha * 1.5f);
        for (int i = 0; i < segments; i++)
        {
            float a = (i / (float)segments) * Mathf.PI * 2f;
            line.SetPosition(i, center + new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius));
        }
    }

    private void ApplyUnderwaterFog()
    {
        if (followCamera == null || !hasWaterLevel)
            return;

        float depth = cachedWaterLevel - followCamera.position.y;
        if (depth < 0.18f)
            return;

        float underwater = Mathf.Clamp01(depth / 3f);
        RenderSettings.fog = true;
        RenderSettings.fogColor = Color.Lerp(RenderSettings.fogColor, new Color(0.26f, 0.62f, 0.76f), underwater);
        RenderSettings.fogDensity = Mathf.Lerp(RenderSettings.fogDensity, 0.052f, underwater);
    }

    private bool TryNearestWaterLevel(Vector3 position, out float waterY, out float horizontalDistance)
    {
        return TryNearestWaterPoint(position, out _, out waterY, out horizontalDistance);
    }

    private bool TryNearestWaterPoint(Vector3 position, out Vector3 surfacePoint, out float waterY, out float horizontalDistance)
    {
        surfacePoint = position;
        waterY = 0f;
        horizontalDistance = float.PositiveInfinity;
        bool found = false;

        var zones = WaterZone.All;
        for (int i = 0; i < zones.Count; i++)
        {
            WaterZone zone = zones[i];
            if (zone == null)
                continue;

            float dist = zone.HorizontalDistance(position);
            if (dist < horizontalDistance)
            {
                horizontalDistance = dist;
                waterY = zone.SurfaceY;
                surfacePoint = zone.ClosestSurfacePoint(position);
                found = true;
            }
        }

        hasWaterLevel = found;
        cachedWaterLevel = waterY;
        return found;
    }

    private bool TryFallbackWaterPlane(Vector3 position, out Vector3 surfacePoint, out float waterY, out float horizontalDistance)
    {
        surfacePoint = position;
        waterY = 0f;
        horizontalDistance = float.PositiveInfinity;

        // Some imported water/ocean surfaces are not reliably discoverable by renderer name.
        // Keep the effect deterministic near the shoreline without enabling it on high inland terrain.
        if (position.y > 80f)
            return false;

        surfacePoint = new Vector3(position.x, waterY, position.z);
        horizontalDistance = Mathf.Abs(position.y - waterY) <= 1.8f ? 0f : 12f;
        hasWaterLevel = true;
        cachedWaterLevel = waterY;
        return true;
    }


    private static Material BuildImpactMaterial()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null)
            shader = Shader.Find("Sprites/Default");
        if (shader == null)
            shader = Shader.Find("Legacy Shaders/Particles/Alpha Blended");

        Material material = new Material(shader)
        {
            name = "Runtime Water Impact Material",
            hideFlags = HideFlags.HideAndDontSave
        };
        Color color = new Color(0.70f, 0.92f, 1f, 0.38f);
        if (material.HasProperty("_Color"))
            material.color = color;
        if (material.HasProperty("_BaseColor"))
            material.SetColor("_BaseColor", color);
        if (material.HasProperty("_TintColor"))
            material.SetColor("_TintColor", color);
        return material;
    }

    private static Material BuildRippleMaterial()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null)
            shader = Shader.Find("Sprites/Default");
        if (shader == null)
            shader = Shader.Find("Legacy Shaders/Particles/Alpha Blended");

        Material material = new Material(shader)
        {
            name = "Runtime Water Ripple Material",
            hideFlags = HideFlags.HideAndDontSave
        };
        material.renderQueue = 5000;
        material.SetInt("_ZWrite", 0);
        material.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always);
        Color color = new Color(0.78f, 0.94f, 1f, 0.42f);
        if (material.HasProperty("_Color"))
            material.color = color;
        if (material.HasProperty("_BaseColor"))
            material.SetColor("_BaseColor", color);
        if (material.HasProperty("_TintColor"))
            material.SetColor("_TintColor", color);
        return material;
    }
}
