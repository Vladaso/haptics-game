using FishNet;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Drives weather from main-quest progress, server-authoritatively:
///   - ≥ 2 of the islanders' quests complete  → Mist (fog rolls in).
///   - all islander quests complete           → Rain (the climactic shift as the
///                                               portal becomes openable).
///
/// Only the server changes weather; EcosystemWeatherController.SetWeather then
/// broadcasts to all clients, so everyone sees the same sky. Manual keys 7/8/9/0
/// remain available for the demo and simply override the current state.
/// </summary>
public sealed class QuestWeatherDirector : MonoBehaviour
{
    private int  _lastStage = -1; // 0 = clear, 1 = fog, 2 = rain

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void RegisterSceneHook() => SceneManager.sceneLoaded += OnSceneLoaded;

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!scene.IsValid()) return;
        string name = scene.name;
        if (string.IsNullOrEmpty(name) || !name.ToLowerInvariant().Contains("main")) return;
        if (FindFirstObjectByType<QuestWeatherDirector>() != null) return;

        GameObject go = new GameObject("Quest Weather Director");
        DontDestroyOnLoad(go);
        go.AddComponent<QuestWeatherDirector>();
    }

    private void OnEnable()  => QuestManager.QuestCompleted += OnQuestCompleted;
    private void OnDisable() => QuestManager.QuestCompleted -= OnQuestCompleted;

    private void OnQuestCompleted(Quest _)
    {
        // Only the authoritative server changes weather (offline counts as server).
        bool isServerOrOffline = InstanceFinder.NetworkManager == null || InstanceFinder.IsServerStarted;
        if (!isServerOrOffline) return;

        var qm = QuestManager.Instance;
        if (qm == null) return;

        // Count the islanders' quests and how many are complete.
        int total = 0, done = 0;
        var counted = new System.Collections.Generic.HashSet<Quest>();
        foreach (var npc in Npc.All)
        {
            if (npc == null || npc.quest == null || !counted.Add(npc.quest)) continue;
            total++;
            if (qm.GetStatus(npc.quest) == QuestStatus.Completed) done++;
        }
        if (total == 0) return;

        int stage = done >= total ? 2 : (done >= 2 ? 1 : 0);
        if (stage <= _lastStage) return; // only escalate
        _lastStage = stage;

        var ctrl = FindFirstObjectByType<EcosystemWeatherController>();
        if (ctrl == null) return;

        if (stage == 1) ctrl.SetWeather(EcosystemWeatherState.Mist);
        else if (stage == 2) ctrl.SetWeather(EcosystemWeatherState.Rain);
    }
}
