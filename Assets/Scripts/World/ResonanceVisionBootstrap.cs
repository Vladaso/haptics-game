using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Attaches EntityHeatSignature components to all relevant entities so they
/// have heat plumes when Resonance Vision is active. Re-runs periodically to
/// catch entities spawned after scene load (animals, networked players).
/// </summary>
public sealed class ResonanceVisionBootstrap : MonoBehaviour
{
    private const float RescanInterval = 2f;
    private float _nextScanTime;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void RegisterSceneHook()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    // Disabled alongside ResonanceVisionMode (the vision overlay is off for now).
    private const bool Enabled = false;

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!Enabled) return;
        if (!scene.IsValid()) return;
        string name = scene.name;
        if (string.IsNullOrEmpty(name) || !name.ToLowerInvariant().Contains("main")) return;
        if (FindFirstObjectByType<ResonanceVisionBootstrap>() != null) return;

        GameObject go = new GameObject("Resonance Vision Bootstrap");
        DontDestroyOnLoad(go);
        go.AddComponent<ResonanceVisionBootstrap>();
    }

    private void Update()
    {
        if (Time.unscaledTime < _nextScanTime) return;
        _nextScanTime = Time.unscaledTime + RescanInterval;
        Rescan();
    }

    private void Rescan()
    {
        // Animals
        var agents = FindObjectsByType<AnimalEcosystemDemoAgent>(FindObjectsSortMode.None);
        foreach (var agent in agents)
        {
            if (agent == null) continue;
            if (agent.GetComponent<EntityHeatSignature>() != null) continue;
            var sig = agent.gameObject.AddComponent<EntityHeatSignature>();
            sig.kind = ClassifyAnimal(agent);
        }

        // Players
        var players = FindObjectsByType<PlayerMovement>(FindObjectsSortMode.None);
        foreach (var p in players)
        {
            if (p == null) continue;
            if (p.GetComponent<EntityHeatSignature>() != null) continue;
            var sig = p.gameObject.AddComponent<EntityHeatSignature>();
            sig.kind = EntityHeatSignature.Kind.Player;
        }

        // Resonance sources
        var sources = FindObjectsByType<ResonanceSource>(FindObjectsSortMode.None);
        foreach (var s in sources)
        {
            if (s == null) continue;
            if (s.GetComponent<EntityHeatSignature>() != null) continue;
            var sig = s.gameObject.AddComponent<EntityHeatSignature>();
            sig.kind = EntityHeatSignature.Kind.ResonanceSource;
            sig.baseHeight = 1.2f; // shorter beam for sources
        }
    }

    private static EntityHeatSignature.Kind ClassifyAnimal(AnimalEcosystemDemoAgent agent)
    {
        return agent.Role switch
        {
            AnimalEcosystemRole.Predator  => EntityHeatSignature.Kind.Predator,
            AnimalEcosystemRole.Companion => EntityHeatSignature.Kind.Companion,
            _                             => EntityHeatSignature.Kind.PreyAnimal,
        };
    }
}
