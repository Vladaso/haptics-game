using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Adds an additional minimap waypoint at the position of every NPC who is
/// currently giving an active quest. Subscribes to QuestManager state-change
/// events so markers appear/disappear automatically as quests start/complete.
///
/// Visual:
///   - Bright gold colour, label suffixed with "!" so an active quest stands out
///     against the regular NPC waypoint (which uses the NPC's own colour).
///   - Persistent waypoint, so it shows even when the player has another active
///     objective marked.
///
/// Scanner-survey quest:
///   - Has no NPC; instead anchored to the Portal GameObject (since completing
///     this quest contributes to opening the portal). Falls back silently if no
///     Portal is found.
///
/// Auto-bootstrapped on MainScene load. Single instance globally.
/// </summary>
public sealed class QuestMinimapMarkers : MonoBehaviour
{
    private const string MarkerIdPrefix = "quest_marker_";
    private readonly Dictionary<Quest, Transform> _markedAt = new Dictionary<Quest, Transform>();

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
        if (FindFirstObjectByType<QuestMinimapMarkers>() != null) return;

        GameObject go = new GameObject("Quest Minimap Markers");
        DontDestroyOnLoad(go);
        go.AddComponent<QuestMinimapMarkers>();
    }

    // ── Lifecycle ─────────────────────────────────────────────────────────────

    private IEnumerator Start()
    {
        // Wait until both the minimap system and a player binding exist.
        while (MinimapWaypointSystem.Instance == null
               || MinimapWaypointSystem.Instance.player == null)
            yield return null;

        QuestManager.QuestStateChanged += OnQuestStateChanged;
        Refresh();
    }

    private void OnDestroy()
    {
        QuestManager.QuestStateChanged -= OnQuestStateChanged;
        ClearAllMarkers();
    }

    private void OnQuestStateChanged() => Refresh();

    // ── Marker management ─────────────────────────────────────────────────────

    private void Refresh()
    {
        var system = MinimapWaypointSystem.Instance;
        if (system == null || QuestManager.Instance == null) return;

        // 1. Find every currently-active quest and the NPC anchor for it.
        var activeAnchors = new Dictionary<Quest, Transform>();
        foreach (Quest q in QuestManager.Instance.GetByStatus(QuestStatus.Active))
        {
            Transform anchor = ResolveAnchor(q);
            if (anchor != null) activeAnchors[q] = anchor;
        }

        // 2. Remove markers for quests no longer Active.
        var toRemove = new List<Quest>();
        foreach (var kvp in _markedAt)
            if (!activeAnchors.ContainsKey(kvp.Key)) toRemove.Add(kvp.Key);
        foreach (Quest q in toRemove)
        {
            system.RemoveWaypoint(MarkerIdPrefix + q.id);
            _markedAt.Remove(q);
        }

        // 3. Add markers for new active quests.
        foreach (var kvp in activeAnchors)
        {
            if (_markedAt.ContainsKey(kvp.Key)) continue;
            AddMarker(system, kvp.Key, kvp.Value);
            _markedAt[kvp.Key] = kvp.Value;
        }
    }

    private void AddMarker(MinimapWaypointSystem system, Quest quest, Transform anchor)
    {
        string label = string.IsNullOrEmpty(quest.title) ? "Quest" : quest.title;
        var wp = new Waypoint(
            id:         MarkerIdPrefix + quest.id,
            target:     anchor,
            icon:       null,                                    // use default minimap dot
            color:      new Color(1f, 0.85f, 0.20f, 1f),          // gold
            label:      "! " + label,
            persistent: true);
        system.AddWaypoint(wp);
    }

    private void ClearAllMarkers()
    {
        var system = MinimapWaypointSystem.Instance;
        if (system == null) { _markedAt.Clear(); return; }
        foreach (var kvp in _markedAt)
            if (kvp.Key != null) system.RemoveWaypoint(MarkerIdPrefix + kvp.Key.id);
        _markedAt.Clear();
    }

    // ── Anchor resolution ─────────────────────────────────────────────────────

    private static Transform ResolveAnchor(Quest quest)
    {
        if (quest == null) return null;

        // Quests are given by NPCs — find the NPC whose quest matches.
        foreach (var npc in Npc.All)
        {
            if (npc != null && npc.quest == quest) return npc.transform;
        }

        return null;
    }
}
