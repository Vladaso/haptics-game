using FishNet;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Glues the resonance scanner into the existing Quest system.
///
/// Flow:
///   1. Auto-bootstraps in MainScene and creates a runtime Quest (no asset file needed).
///   2. Auto-starts the quest the first time the player raises the probe (Q).
///   3. Every successful ResonanceSource recovery (press E in range) adds +1 progress.
///   4. At target count, quest completes — PortalGuide picks it up via QuestCompleted.
///   5. On completion, briefly cycles weather to Storm to give a tangible reward signal.
///
/// The quest is added to PortalGuide.requiredQuests so completing it contributes to
/// the portal unlock condition.
/// </summary>
public sealed class ResonanceSurveyQuest : MonoBehaviour
{
    public static ResonanceSurveyQuest Instance { get; private set; }
    public static Quest CurrentQuest { get; private set; }

    private const int   TargetCount   = 3;
    private const float StormDuration = 18f; // seconds of storm reward
    private bool _started;
    private bool _completed;
    private int  _progress;
    private float _stormEndTime = -1f;
    private EcosystemWeatherState _weatherBeforeStorm = EcosystemWeatherState.Clear;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void RegisterSceneHook()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!scene.IsValid()) return;
        string name = scene.name;
        if (string.IsNullOrEmpty(name) || !name.ToLowerInvariant().Contains("main")) return;
        if (Instance != null) return;

        GameObject go = new GameObject("Resonance Survey Quest");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<ResonanceSurveyQuest>();
    }

    private void Awake()
    {
        // Build a runtime Quest ScriptableObject — same shape as the asset-file ones.
        Quest q = ScriptableObject.CreateInstance<Quest>();
        q.id          = "quest_resonance_survey";
        q.title       = "Geological Survey";
        q.description = "Use the resonance scanner (Q) to locate subterranean materials. "
                      + "Press E while near a revealed sample to recover it. "
                      + "Recover 3 samples to complete the survey.";
        q.targetCount = TargetCount;
        CurrentQuest = q;
    }

    // ── External hooks ────────────────────────────────────────────────────────

    /// Called from ResonanceProbeController when the player first raises the probe.
    public void EnsureStarted()
    {
        if (_started || CurrentQuest == null) return;
        _started = true;
        QuestManager.Instance?.StartQuest(CurrentQuest);
    }

    /// Called from ResonanceSource.TryRecover after a successful recovery.
    public void OnSampleRecovered()
    {
        if (CurrentQuest == null || _completed) return;
        if (!_started) EnsureStarted();

        _progress++;
        QuestManager.Instance?.AddProgress(CurrentQuest, 1);

        if (_progress >= TargetCount && !_completed)
        {
            _completed = true;
            // QuestManager already auto-completes when progress >= target, but be explicit.
            QuestManager.Instance?.CompleteQuest(CurrentQuest);
            TriggerWeatherReward();
        }
    }

    // ── Weather reward ────────────────────────────────────────────────────────

    private void TriggerWeatherReward()
    {
        EcosystemWeatherController ctrl = FindFirstObjectByType<EcosystemWeatherController>();
        if (ctrl == null) return;

        // On a networked client, route the weather change through the existing
        // broadcast mechanism so all players see the storm.
        bool isClient = InstanceFinder.NetworkManager != null && InstanceFinder.IsClientStarted;
        bool isServer = InstanceFinder.IsServerStarted;
        if (isServer || !isClient)
        {
            _weatherBeforeStorm = EcosystemWeatherState.Clear;
            ctrl.SetWeather(EcosystemWeatherState.Storm);
        }
        else
        {
            InstanceFinder.ClientManager.Broadcast(new WeatherRequestBroadcast { State = EcosystemWeatherState.Storm });
        }
        _stormEndTime = Time.time + StormDuration;
    }

    private void Update()
    {
        if (_stormEndTime < 0f || Time.time < _stormEndTime) return;

        // Restore clear weather once the storm window is over.
        EcosystemWeatherController ctrl = FindFirstObjectByType<EcosystemWeatherController>();
        if (ctrl != null)
        {
            bool isClient = InstanceFinder.NetworkManager != null && InstanceFinder.IsClientStarted;
            bool isServer = InstanceFinder.IsServerStarted;
            if (isServer || !isClient)
                ctrl.SetWeather(EcosystemWeatherState.Clear);
            else
                InstanceFinder.ClientManager.Broadcast(new WeatherRequestBroadcast { State = EcosystemWeatherState.Clear });
        }
        _stormEndTime = -1f;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }
}
