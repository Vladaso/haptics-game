using FishNet;
using FishNet.Broadcast;
using FishNet.Connection;
using FishNet.Transporting;
using UnityEngine;
using UnityEngine.InputSystem;

#if UNITY_EDITOR
using UnityEditor;
#endif

public sealed class EcosystemWeatherController : MonoBehaviour
{
    [SerializeField] private EcosystemWeatherState state = EcosystemWeatherState.Clear;
    [SerializeField] private bool showDebugOverlay = false;
    [SerializeField] private float transitionSpeed = 0.55f;
    [SerializeField] private float stormLightningInterval = 7f;
    [SerializeField] private AudioClip calmRainClip;
    [SerializeField] private AudioClip strongRainClip;

    private ParticleSystem rainSystem;
    private Light lightningLight;
    private AudioSource rainAudio;
    private AudioSource thunderAudio;
    private AudioClip proceduralCalmRainClip;
    private AudioClip proceduralStrongRainClip;
    private Material rainMaterial;
    private Transform followCamera;
    private float targetIntensity;
    private float intensity;
    private float nextLightningTime;
    private bool previousFogEnabled;
    private Color previousFogColor;
    private float previousFogDensity;
    private Light sunLight;
    private float lastKnownSunIntensity = 1f;
    private Color lastKnownSunColor = Color.white;
    private float nextRainHapticTime;
    [SerializeField] private bool autoWeatherCycle = false;
    [SerializeField] private float autoWeatherCycleMinutes = 2f;
    private float nextAutoWeatherTime;
    private static readonly EcosystemWeatherState[] WeatherCycle =
    {
        EcosystemWeatherState.Clear,
        EcosystemWeatherState.Mist,
        EcosystemWeatherState.MistRain,
        EcosystemWeatherState.Rain,
        EcosystemWeatherState.Storm,
    };
    private bool headless;
    private bool isNetworked;

    // A dedicated/headless server has no graphics device and strips all shaders
    // (Dedicated Server Optimizations). Building the cosmetic weather rig there
    // throws on new Material(nullShader) and would crash startup before networking.
    private static bool IsHeadless()
        => Application.isBatchMode
           || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (IsHeadless())
            return;
        if (!IsGameplayScene())
            return;
        if (FindObjectsByType<EcosystemWeatherController>(FindObjectsSortMode.None).Length > 0)
            return;

        GameObject go = new GameObject("Ecosystem Weather Controller");
        go.AddComponent<EcosystemWeatherController>();
    }

    private static bool IsGameplayScene()
    {
        string name = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        return string.IsNullOrEmpty(name) || name.ToLowerInvariant().Contains("main");
    }

    public static EcosystemWeatherController Ensure()
    {
        EcosystemWeatherController existing = FindFirstObjectByType<EcosystemWeatherController>();
        if (existing != null)
            return existing;

        GameObject go = new GameObject("Ecosystem Weather Controller");
        return go.AddComponent<EcosystemWeatherController>();
    }

    private void Awake()
    {
        headless = IsHeadless();
        isNetworked = InstanceFinder.NetworkManager != null;
        nextAutoWeatherTime = Time.time + autoWeatherCycleMinutes * 60f;
        if (isNetworked)
        {
            InstanceFinder.ClientManager.RegisterBroadcast<WeatherBroadcast>(OnWeatherBroadcast);
            if (InstanceFinder.ServerManager != null)
            {
                InstanceFinder.ServerManager.OnRemoteConnectionState += OnRemoteConnectionState;
                InstanceFinder.ServerManager.RegisterBroadcast<WeatherRequestBroadcast>(OnWeatherRequest, false);
            }
        }

        // On a headless server there is no rendering, audio or input to drive.
        // Keep the broadcast registration above so the object is still a valid
        // network listener, but never touch graphics resources.
        if (headless)
            return;

        previousFogEnabled = RenderSettings.fog;
        previousFogColor = RenderSettings.fogColor;
        previousFogDensity = RenderSettings.fogDensity;
        calmRainClip = calmRainClip != null ? calmRainClip : LoadClip("Assets/External/Nature - Essentials/Ambiance_Rain_Calm_Loop_Stereo.wav");
        strongRainClip = strongRainClip != null ? strongRainClip : LoadClip("Assets/External/Nature - Essentials/Ambiance_Rain_Strong_Loop_Stereo.wav");
        BuildWeatherRig();
        SetWeather(state);
    }

    private void OnDestroy()
    {
        if (isNetworked)
        {
            if (InstanceFinder.ClientManager != null)
                InstanceFinder.ClientManager.UnregisterBroadcast<WeatherBroadcast>(OnWeatherBroadcast);
            if (InstanceFinder.ServerManager != null)
            {
                InstanceFinder.ServerManager.OnRemoteConnectionState -= OnRemoteConnectionState;
                InstanceFinder.ServerManager.UnregisterBroadcast<WeatherRequestBroadcast>(OnWeatherRequest);
            }
        }

        if (headless)
            return;

        RenderSettings.fog = previousFogEnabled;
        RenderSettings.fogColor = previousFogColor;
        RenderSettings.fogDensity = previousFogDensity;
    }

    private void Update()
    {
        // Auto-cycle runs on server even when headless — state change + broadcast both work without graphics.
        bool canControlWeather = !isNetworked || InstanceFinder.IsServerStarted;
        if (autoWeatherCycle && canControlWeather && Time.time >= nextAutoWeatherTime)
        {
            nextAutoWeatherTime = Time.time + autoWeatherCycleMinutes * 60f;
            SetWeather(NextWeatherInCycle(state));
        }

        if (headless)
            return;

        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            if (canControlWeather)
            {
                if (keyboard.digit7Key.wasPressedThisFrame) SetWeather(EcosystemWeatherState.Clear);
                if (keyboard.digit8Key.wasPressedThisFrame) SetWeather(EcosystemWeatherState.MistRain);
                if (keyboard.digit9Key.wasPressedThisFrame) SetWeather(EcosystemWeatherState.Rain);
                if (keyboard.digit0Key.wasPressedThisFrame) SetWeather(EcosystemWeatherState.Storm);
            }
            else if (isNetworked)
            {
                // Client: forward weather request to server via broadcast — server will re-broadcast to all.
                if (keyboard.digit7Key.wasPressedThisFrame)
                    InstanceFinder.ClientManager.Broadcast(new WeatherRequestBroadcast { State = EcosystemWeatherState.Clear });
                if (keyboard.digit8Key.wasPressedThisFrame)
                    InstanceFinder.ClientManager.Broadcast(new WeatherRequestBroadcast { State = EcosystemWeatherState.MistRain });
                if (keyboard.digit9Key.wasPressedThisFrame)
                    InstanceFinder.ClientManager.Broadcast(new WeatherRequestBroadcast { State = EcosystemWeatherState.Rain });
                if (keyboard.digit0Key.wasPressedThisFrame)
                    InstanceFinder.ClientManager.Broadcast(new WeatherRequestBroadcast { State = EcosystemWeatherState.Storm });
            }
        }

        followCamera = Camera.main != null ? Camera.main.transform : followCamera;
        if (followCamera != null)
            transform.position = followCamera.position + Vector3.up * 8f;

        intensity = Mathf.MoveTowards(intensity, targetIntensity, transitionSpeed * Time.deltaTime);
        ApplyRain();
        ApplyRainHaptics();
        ApplyLightning();
        EcosystemEnvironmentField.SetWeather(state, intensity);
    }

    private void LateUpdate()
    {
        if (headless)
            return;

        ApplyFogAndLighting();
    }

    private void OnGUI()
    {
        if (!showDebugOverlay)
            return;

        GUI.depth = 505;
        GUI.color = new Color(0f, 0f, 0f, 0.42f);
        GUI.DrawTexture(new Rect(12f, 238f, 440f, 54f), Texture2D.whiteTexture);
        GUI.color = new Color(0.72f, 0.92f, 1f, 0.95f);
        GUI.Label(new Rect(22f, 244f, 420f, 22f), $"Weather: {state}  intensity {intensity:0.00}");
        GUI.color = new Color(0.9f, 0.95f, 1f, 0.9f);
        GUI.Label(new Rect(22f, 266f, 420f, 22f), "7 clear  8 mist+rain  9 rain  0 storm");
    }

    public void SetWeather(EcosystemWeatherState next)
    {
        state = next;
        if (isNetworked && InstanceFinder.IsServerStarted)
            InstanceFinder.ServerManager.Broadcast(new WeatherBroadcast { State = next });
        targetIntensity = next == EcosystemWeatherState.Clear ? 0f
            : next == EcosystemWeatherState.Mist ? 0.55f
            : next == EcosystemWeatherState.MistRain ? 0.82f
            : next == EcosystemWeatherState.Rain ? 0.76f
            : 1f;

        if (state == EcosystemWeatherState.Storm)
            nextLightningTime = Time.time + Random.Range(2f, 4f);
    }

    private void BuildWeatherRig()
    {
        ParticleSystem rain = new GameObject("Procedural Rain Sheet").AddComponent<ParticleSystem>();
        rain.transform.SetParent(transform, false);
        rain.transform.localPosition = Vector3.zero;
        rainSystem = rain;

        ParticleSystem.MainModule main = rain.main;
        main.loop = true;
        main.startLifetime = 0.92f;
        main.startSpeed = 11f;
        main.startSize = 0.018f;
        main.maxParticles = 420;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.gravityModifier = 0.42f;

        ParticleSystem.EmissionModule emission = rain.emission;
        emission.rateOverTime = 0f;

        ParticleSystem.ShapeModule shape = rain.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(28f, 1f, 28f);

        ParticleSystem.VelocityOverLifetimeModule velocity = rain.velocityOverLifetime;
        velocity.enabled = true;
        velocity.space = ParticleSystemSimulationSpace.World;
        velocity.x = new ParticleSystem.MinMaxCurve(-0.7f, -0.25f);
        velocity.y = new ParticleSystem.MinMaxCurve(-13f, -8f);
        velocity.z = new ParticleSystem.MinMaxCurve(-0.35f, 0.12f);

        ParticleSystemRenderer renderer = rain.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Stretch;
        renderer.lengthScale = 0.62f;
        renderer.velocityScale = 0.08f;
        renderer.material = BuildRainMaterial();

        lightningLight = new GameObject("Storm Lightning Flash").AddComponent<Light>();
        lightningLight.transform.SetParent(transform, false);
        lightningLight.type = LightType.Directional;
        lightningLight.color = new Color(0.64f, 0.78f, 1f);
        lightningLight.intensity = 0f;

        rainAudio = gameObject.AddComponent<AudioSource>();
        rainAudio.loop = true;
        rainAudio.spatialBlend = 0f;
        rainAudio.playOnAwake = false;

        thunderAudio = gameObject.AddComponent<AudioSource>();
        thunderAudio.loop = false;
        thunderAudio.spatialBlend = 0f;
        thunderAudio.playOnAwake = false;
    }

    private void ApplyFogAndLighting()
    {
        RenderSettings.fog = intensity > 0.03f || previousFogEnabled;
        Color clearFog = previousFogEnabled ? previousFogColor : new Color(0.74f, 0.86f, 1f);
        Color stormFog = state == EcosystemWeatherState.Mist
            ? new Color(0.70f, 0.78f, 0.82f)
            : state == EcosystemWeatherState.Storm
                ? new Color(0.28f, 0.34f, 0.40f)
                : state == EcosystemWeatherState.MistRain
                    ? new Color(0.52f, 0.62f, 0.68f)
                : new Color(0.48f, 0.58f, 0.66f);
        RenderSettings.fogColor = Color.Lerp(clearFog, stormFog, intensity);
        float targetFogDensity = state == EcosystemWeatherState.Storm ? 0.024f : state == EcosystemWeatherState.MistRain ? 0.018f : 0.014f;
        RenderSettings.fogDensity = Mathf.Lerp(previousFogDensity, targetFogDensity, intensity);

        if (sunLight == null)
            sunLight = RenderSettings.sun != null ? RenderSettings.sun : FindFirstObjectByType<Light>();
        if (sunLight == null)
            return;

        if (sunLight.intensity > 0.03f)
            lastKnownSunIntensity = sunLight.intensity;
        if (sunLight.color.maxColorComponent > 0.02f)
            lastKnownSunColor = sunLight.color;

        float dim = state == EcosystemWeatherState.Storm ? 0.54f : state == EcosystemWeatherState.MistRain ? 0.72f : state == EcosystemWeatherState.Rain ? 0.76f : 0.86f;
        Color weatherTint = state == EcosystemWeatherState.Storm
            ? new Color(0.66f, 0.74f, 0.86f)
            : new Color(0.78f, 0.86f, 0.92f);
        sunLight.intensity = Mathf.Max(0.02f, lastKnownSunIntensity * Mathf.Lerp(1f, dim, intensity));
        sunLight.color = Color.Lerp(lastKnownSunColor, weatherTint, intensity * 0.28f);
    }

    private void ApplyRain()
    {
        if (rainSystem == null)
            return;

        bool shouldRain = state == EcosystemWeatherState.Rain || state == EcosystemWeatherState.MistRain || state == EcosystemWeatherState.Storm;
        ParticleSystem.EmissionModule emission = rainSystem.emission;
        float weatherRainScale = state == EcosystemWeatherState.Storm ? 1f : 0.62f;
        emission.rateOverTime = shouldRain ? Mathf.Lerp(35f, 210f, intensity) * weatherRainScale : 0f;

        if (shouldRain && !rainSystem.isPlaying)
            rainSystem.Play();
        if (!shouldRain && rainSystem.isPlaying && intensity <= 0.02f)
            rainSystem.Stop();

        AudioClip clip = state == EcosystemWeatherState.Storm ? strongRainClip : calmRainClip;
        if (clip == null)
        {
            if (state == EcosystemWeatherState.Storm)
                clip = proceduralStrongRainClip != null ? proceduralStrongRainClip : proceduralStrongRainClip = CreateProceduralRainLoop(true);
            else
                clip = proceduralCalmRainClip != null ? proceduralCalmRainClip : proceduralCalmRainClip = CreateProceduralRainLoop(false);
        }
        if (clip != null && rainAudio.clip != clip)
        {
            rainAudio.clip = clip;
            rainAudio.Play();
        }

        rainAudio.volume = shouldRain ? Mathf.Lerp(0.14f, state == EcosystemWeatherState.Storm ? 0.68f : 0.42f, intensity) : Mathf.MoveTowards(rainAudio.volume, 0f, Time.deltaTime * 0.7f);
        if (!shouldRain && rainAudio.volume <= 0.01f && rainAudio.isPlaying)
            rainAudio.Stop();
    }

    private void ApplyRainHaptics()
    {
        bool shouldRain = state == EcosystemWeatherState.Rain || state == EcosystemWeatherState.MistRain || state == EcosystemWeatherState.Storm;
        if (!shouldRain || intensity < 0.08f || Time.time < nextRainHapticTime)
            return;

        float stormBias = state == EcosystemWeatherState.Storm ? 1f : 0f;
        float baseAmplitude = Mathf.Lerp(0.025f, 0.105f, intensity) + stormBias * 0.025f;
        float amplitude = Mathf.Clamp01(baseAmplitude * Random.Range(0.82f, 1.12f));
        float frequency = Mathf.Lerp(22f, state == EcosystemWeatherState.Storm ? 46f : 34f, intensity);
        float duration = Mathf.Lerp(0.09f, 0.20f, intensity);
        ResonanceHapticSemantic semantic = state == EcosystemWeatherState.Storm
            ? ResonanceHapticSemantic.Storm
            : ResonanceHapticSemantic.Rain;
        int priority = state == EcosystemWeatherState.Storm ? 18 : 10;

        ResonanceHapticBridge.EmitAmbient(
            new ResonanceHapticEvent(
                semantic,
                ResonanceHapticPattern.Noise,
                amplitude,
                frequency * Random.Range(0.86f, 1.10f),
                duration,
                priority,
                intensity),
            0.45f);

        float interval = state == EcosystemWeatherState.Storm
            ? Random.Range(0.28f, 0.48f)
            : Random.Range(0.42f, 0.72f);
        nextRainHapticTime = Time.time + interval;
    }

    private void ApplyLightning()
    {
        if (lightningLight == null)
            return;

        lightningLight.intensity = Mathf.MoveTowards(lightningLight.intensity, 0f, Time.deltaTime * 7f);
        if (state != EcosystemWeatherState.Storm || intensity < 0.8f || Time.time < nextLightningTime)
            return;

        nextLightningTime = Time.time + Random.Range(stormLightningInterval * 0.65f, stormLightningInterval * 1.35f);
        Vector3 strike = followCamera != null
            ? followCamera.position + followCamera.forward * Random.Range(14f, 30f) + Random.insideUnitSphere * 8f
            : transform.position + Random.insideUnitSphere * 20f;
        strike.y = GroundY(strike) + 0.2f;
        EcosystemEnvironmentField.RegisterLightning(strike);
        lightningLight.transform.rotation = Quaternion.Euler(Random.Range(45f, 78f), Random.Range(0f, 360f), 0f);
        lightningLight.intensity = Random.Range(2.6f, 4.4f);
        ResonanceHapticBridge.Emit(new ResonanceHapticEvent(
            ResonanceHapticSemantic.Lightning,
            ResonanceHapticPattern.Jitter,
            0.95f,
            58f,
            0.42f,
            100,
            1f));
    }

    private static float GroundY(Vector3 position)
    {
        Vector3 start = position + Vector3.up * 40f;
        if (Physics.Raycast(start, Vector3.down, out RaycastHit hit, 100f, ~0, QueryTriggerInteraction.Ignore))
            return hit.point.y;
        return position.y;
    }

    private Material BuildRainMaterial()
    {
        if (rainMaterial != null)
            return rainMaterial;

        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null)
            shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null)
            shader = Shader.Find("Sprites/Default");
        if (shader == null)
            shader = Shader.Find("Legacy Shaders/Particles/Alpha Blended");
        if (shader == null)
        {
            // No shaders available (e.g. shaders stripped from the build).
            // Bail out gracefully instead of throwing in the Material constructor.
            Debug.LogWarning("EcosystemWeatherController: no rain shader available; skipping rain material.");
            return null;
        }

        rainMaterial = new Material(shader)
        {
            name = "Runtime Rain Streak Material",
            hideFlags = HideFlags.HideAndDontSave
        };
        Color rainColor = new Color(0.66f, 0.86f, 1f, 0.28f);
        if (rainMaterial.HasProperty("_Color"))
            rainMaterial.color = rainColor;
        if (rainMaterial.HasProperty("_BaseColor"))
            rainMaterial.SetColor("_BaseColor", rainColor);
        if (rainMaterial.HasProperty("_TintColor"))
            rainMaterial.SetColor("_TintColor", rainColor);
        return rainMaterial;
    }

    private static AudioClip CreateProceduralRainLoop(bool strong)
    {
        const int frequency = 22050;
        int samples = frequency * 2;
        float[] data = new float[samples];
        float noise = 0f;
        float gain = strong ? 0.085f : 0.045f;
        for (int i = 0; i < samples; i++)
        {
            noise = Mathf.Lerp(noise, Random.Range(-1f, 1f), strong ? 0.42f : 0.22f);
            data[i] = noise * gain;
        }

        AudioClip clip = AudioClip.Create(strong ? "Procedural Strong Rain" : "Procedural Calm Rain", samples, 1, frequency, false);
        clip.SetData(data, 0);
        return clip;
    }

    private static AudioClip LoadClip(string path)
    {
#if UNITY_EDITOR
        return AssetDatabase.LoadAssetAtPath<AudioClip>(path);
#else
        return null;
#endif
    }

    private void OnRemoteConnectionState(NetworkConnection conn, RemoteConnectionStateArgs args)
    {
        if (args.ConnectionState != RemoteConnectionState.Started || !InstanceFinder.IsServerStarted)
            return;
        InstanceFinder.ServerManager.Broadcast(conn, new WeatherBroadcast { State = state });
    }

    private void OnWeatherBroadcast(WeatherBroadcast msg, Channel channel)
    {
        if (InstanceFinder.IsServerStarted)
            return;
        SetWeather(msg.State);
    }

    private void OnWeatherRequest(NetworkConnection conn, WeatherRequestBroadcast msg, Channel channel)
    {
        if (!InstanceFinder.IsServerStarted)
            return;
        SetWeather(msg.State);
    }

    private static EcosystemWeatherState NextWeatherInCycle(EcosystemWeatherState current)
    {
        for (int i = 0; i < WeatherCycle.Length; i++)
        {
            if (WeatherCycle[i] == current)
                return WeatherCycle[(i + 1) % WeatherCycle.Length];
        }
        return WeatherCycle[0];
    }
}

public struct WeatherBroadcast : IBroadcast
{
    public EcosystemWeatherState State;
}

public struct WeatherRequestBroadcast : IBroadcast
{
    public EcosystemWeatherState State;
}
