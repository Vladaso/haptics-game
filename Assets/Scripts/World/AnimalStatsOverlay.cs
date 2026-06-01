using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>
/// Optional on-screen overlay that lists every nearby animal with its role,
/// current FSM state label, and fear level. Toggled with F.
///
/// Auto-bootstrapped in MainScene. Hidden by default; the user enables it
/// with F when they want to inspect what the animals are doing. Reads
/// directly from AnimalEcosystemDemoAgent's public properties — no agent-
/// side changes required.
/// </summary>
public sealed class AnimalStatsOverlay : MonoBehaviour
{
    private bool visible = false;
    private const float ListRadius = 60f;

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
        if (FindFirstObjectByType<AnimalStatsOverlay>() != null) return;

        GameObject go = new GameObject("Animal Stats Overlay");
        DontDestroyOnLoad(go);
        go.AddComponent<AnimalStatsOverlay>();
    }

    private void Update()
    {
        Keyboard kb = Keyboard.current;
        if (kb != null && kb.fKey.wasPressedThisFrame)
            visible = !visible;
    }

    private void OnGUI()
    {
        if (!visible) return;

        Camera cam = Camera.main;
        if (cam == null) return;

        AnimalEcosystemDemoAgent[] agents = FindObjectsByType<AnimalEcosystemDemoAgent>(FindObjectsSortMode.None);

        // Header panel — top left, summary + hint
        float headerW = 360f;
        float headerH = 64f;
        GUI.depth = 200;
        GUI.color = new Color(0f, 0f, 0f, 0.6f);
        GUI.DrawTexture(new Rect(8f, 8f, headerW, headerH), Texture2D.whiteTexture);
        GUI.color = new Color(0.78f, 1f, 0.85f);
        GUI.Label(new Rect(16f, 12f, headerW - 16f, 22f), $"ANIMAL STATS  ({agents.Length} agents)");
        GUI.color = new Color(0.85f, 0.92f, 1f, 0.82f);
        if (agents.Length == 0)
            GUI.Label(new Rect(16f, 32f, headerW - 16f, 20f), "(AI runs on the host — server-authoritative)");
        else
            GUI.Label(new Rect(16f, 32f, headerW - 16f, 20f), $"Scenario: {AnimalEcosystemDemoSpawner.CurrentScenario}");
        GUI.Label(new Rect(16f, 48f, headerW - 16f, 20f), "Press F to hide");

        // Per-agent labels in world space
        Vector3 camPos = cam.transform.position;
        foreach (AnimalEcosystemDemoAgent agent in agents)
        {
            if (agent == null) continue;
            float dist = Vector3.Distance(camPos, agent.transform.position);
            if (dist > ListRadius) continue;

            Vector3 screen = cam.WorldToScreenPoint(agent.transform.position + Vector3.up * 1.9f);
            if (screen.z <= 0f) continue;

            string label = agent.DecisionLabel;
            // Second line makes the "why" explicit: dominant fear cause + drive values.
            string detail = $"fear {agent.Fear:0.00}  cur {agent.Curiosity:0.0}  · {agent.FearCause}";
            Rect rect = new Rect(screen.x - 120f, Screen.height - screen.y - 8f, 240f, 36f);
            GUI.color = new Color(0f, 0f, 0f, 0.55f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = TintForRole(agent.Role);
            GUI.Label(new Rect(rect.x + 5f, rect.y + 1f, rect.width - 10f, 18f), label);
            GUI.color = new Color(0.92f, 0.95f, 1f, 0.92f);
            GUI.Label(new Rect(rect.x + 5f, rect.y + 18f, rect.width - 10f, 18f), detail);
        }
    }

    private static Color TintForRole(AnimalEcosystemRole role) => role switch
    {
        AnimalEcosystemRole.Predator  => new Color(1f, 0.58f, 0.42f),
        AnimalEcosystemRole.Skittish  => new Color(1f, 0.92f, 0.55f),
        AnimalEcosystemRole.Companion => new Color(0.65f, 0.85f, 1f),
        _                             => new Color(0.74f, 1f, 0.82f),
    };
}
